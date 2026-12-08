using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

internal sealed class SourceScanner
{
    internal const string Baseline = "dc2b71ed99efc3701fb1330cd3b5d709132a0466";

    private static readonly Regex CommitPattern = new Regex(
        @"(?:\+g?|[-.]g)([a-f0-9]{7,40})(?=$|[\s.+-])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private readonly string tools;
    private readonly string cache;
    private readonly string lmmsFolder;

    internal SourceScanner(string package, string workingRoot, string lmmsFolder)
    {
        this.lmmsFolder = lmmsFolder;
        tools = Path.Combine(package, "tools");
        cache = Path.Combine(workingRoot, "cache");
    }

    internal static string CommitFromVersion(string version)
    {
        return CommitPattern.Match(version).Groups[1].Value.ToLowerInvariant();
    }

    internal Catalog ReadVersion(string commit, Catalog baseline, Action<string> progress)
    {
        if (commit.Length == 0)
            throw new InvalidOperationException("这个 lmms.exe 的版本信息未包含 Git 提交号。");

        if (Baseline.StartsWith(commit, StringComparison.Ordinal))
            return baseline;

        Directory.CreateDirectory(cache);
        string cached = Path.Combine(cache, commit + ".ts");
        if (File.Exists(cached))
        {
            Catalog saved = Catalog.Load(cached);
            if (saved.Count == 0)
                throw new InvalidDataException("缓存的词条清单为空。");
            return saved;
        }

        string scratch = Path.Combine(cache, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(scratch);
        try
        {
            string archive = Path.Combine(scratch, "lmms-source.zip");
            progress("从 GitHub 下载所选版本的 LMMS 源码…");
            string resolved = ResolveCommit(commit);
            Download(new Uri("https://codeload.github.com/LMMS/lmms/zip/" + resolved), archive);
            var sourceRoot = Directory.CreateDirectory(Path.Combine(scratch, "source"));
            ExtractSources(archive, sourceRoot.FullName, resolved);

            progress("提取这个提交中的 Qt 界面词条…");
            string output = Path.Combine(scratch, "upstream.ts");
            string arguments = "-no-obsolete -locations none -extensions cpp,c,cxx,h,hpp,hxx,ui " +
                "-I include src include plugins -source-language en -target-language zh_CN -ts " + Quote(output);
            RunTool("lupdate", arguments, sourceRoot.FullName);
            Catalog result = Catalog.Load(output);
            if (result.Count == 0)
                throw new InvalidDataException("未能从这个提交提取到界面词条。");
            File.Move(output, cached);
            return result;
        }
        finally
        {
            if (Directory.Exists(scratch))
            {
                try { Directory.Delete(scratch, true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    internal void Compile(string ts, string qm)
    {
        RunTool("lrelease", "-nounfinished " + Quote(ts) + " -qm " + Quote(qm), tools);
        if (!File.Exists(qm) || new FileInfo(qm).Length <= 16)
            throw new InvalidDataException("无法生成有效的简体中文 QM 文件。");
    }

    private static string ResolveCommit(string commit)
    {
        if (commit.Length == 40)
            return commit;

        var request = NewRequest(new Uri("https://api.github.com/repos/LMMS/lmms/commits/" + commit));
        request.Accept = "application/vnd.github.sha";
        using (WebResponse response = request.GetResponse())
        using (var reader = new StreamReader(response.GetResponseStream()))
        {
            string resolved = reader.ReadToEnd().Trim().ToLowerInvariant();
            if (!Regex.IsMatch(resolved, @"\A[a-f0-9]{40}\z") ||
                !resolved.StartsWith(commit, StringComparison.Ordinal))
                throw new InvalidDataException("GitHub 返回了无法核对的 LMMS 提交号。");
            return resolved;
        }
    }

    private static HttpWebRequest NewRequest(Uri url)
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        var request = (HttpWebRequest)WebRequest.Create(url);
        request.UserAgent = "LMMS-Chinese-Patch/1.0";
        request.Timeout = 30000;
        request.ReadWriteTimeout = 30000;
        return request;
    }

    private static void Download(Uri url, string file)
    {
        var request = NewRequest(url);
        const long maxSize = 100L * 1024 * 1024;
        using (WebResponse response = request.GetResponse())
        using (Stream input = response.GetResponseStream())
        using (var output = File.Create(file))
        {
            var buffer = new byte[65536];
            var timer = Stopwatch.StartNew();
            int size;
            while ((size = input.Read(buffer, 0, buffer.Length)) != 0)
            {
                if (output.Length + size > maxSize || timer.Elapsed > TimeSpan.FromMinutes(2))
                    throw new IOException("源码下载超过大小或时间上限。");
                output.Write(buffer, 0, size);
            }
        }
    }

    private static void ExtractSources(string zip, string destination, string commit)
    {
        string safeRoot = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;
        string archiveRoot = "lmms-" + commit + "/";
        string[] folders = { "src/", "include/", "plugins/" };
        string[] extensions = { ".cpp", ".c", ".cxx", ".h", ".hpp", ".hxx", ".ui" };
        long bytes = 0;
        using (ZipArchive archive = ZipFile.OpenRead(zip))
        {
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                if (!entry.FullName.StartsWith(archiveRoot, StringComparison.OrdinalIgnoreCase))
                    continue;
                string relative = entry.FullName.Substring(archiveRoot.Length);
                if (!folders.Any(folder => relative.StartsWith(folder, StringComparison.Ordinal)) ||
                    !extensions.Contains(Path.GetExtension(relative), StringComparer.OrdinalIgnoreCase))
                    continue;

                string target = Path.GetFullPath(Path.Combine(destination, relative));
                bytes += entry.Length;
                if (!target.StartsWith(safeRoot, StringComparison.OrdinalIgnoreCase) || bytes > (100L * 1024 * 1024))
                    throw new InvalidDataException("源码压缩包包含异常路径或大小。");
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                entry.ExtractToFile(target);
            }
        }
        if (folders.Any(folder => !Directory.Exists(Path.Combine(destination, folder))))
            throw new InvalidDataException("下载的压缩包缺少与此提交对应的 LMMS 源码。");
    }

    private void RunTool(string name, string arguments, string directory)
    {
        var info = new ProcessStartInfo(Path.Combine(tools, name + ".exe"), arguments)
        {
            WorkingDirectory = directory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        info.EnvironmentVariables["PATH"] = tools + ";" + lmmsFolder + ";" + info.EnvironmentVariables["PATH"];
        using (Process process = Process.Start(info))
        {
            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Task<string> errors = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(90000))
            {
                process.Kill();
                throw new IOException(name + " 运行超时。");
            }
            if (process.ExitCode != 0)
            {
                string detail = (errors.GetAwaiter().GetResult() + "\n" + output.GetAwaiter().GetResult()).Trim();
                if (detail.Length > 700)
                    detail = detail.Substring(0, 700);
                throw new IOException(name + " 运行失败（" + process.ExitCode + "）。" + detail);
            }
        }
    }

    private static string Quote(string path) { return "\"" + path + "\""; }
}
