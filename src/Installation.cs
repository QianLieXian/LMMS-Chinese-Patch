using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml;
using System.Xml.Linq;

internal sealed class LmmsInstallation
{
    internal readonly string Folder;
    internal readonly string Exe;
    internal readonly string Version;
    internal readonly string Commit;

    internal LmmsInstallation(string folder)
    {
        Folder = Path.GetFullPath(folder);
        Exe = Path.Combine(Folder, "lmms.exe");
        if (!File.Exists(Exe) || !File.Exists(Path.Combine(Folder, "Qt6Core.dll")))
            throw new InvalidDataException("请选择包含 lmms.exe 和 Qt6Core.dll 的 LMMS 主目录。");

        FileVersionInfo version = FileVersionInfo.GetVersionInfo(Exe);
        if (!String.Equals(version.ProductName, "LMMS", StringComparison.OrdinalIgnoreCase) ||
            String.IsNullOrWhiteSpace(version.ProductVersion))
            throw new InvalidDataException("该目录中的 lmms.exe 缺少有效的 LMMS 版本信息。");

        Version = version.ProductVersion.Trim();
        Commit = SourceScanner.CommitFromVersion(Version);
    }

    internal string PreferenceFile
    {
        get
        {
            string profile = File.Exists(Path.Combine(Folder, "portable_mode.txt"))
                ? Folder : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(profile, ".lmmsrc.xml");
        }
    }
}

internal sealed class InstallResult
{
    internal string ReportFolder;
    internal string Summary;
}

internal sealed class Installation
{
    internal const string Repository = "https://github.com/QianLieXian/LMMS-Chinese-Patch";
    internal const string ShortcutName = "LMMS 简体中文.lnk";

    internal static readonly string LocalRoot = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LMMS-Chinese-Patch");

    private static readonly string ActiveFile = Path.Combine(LocalRoot, "installation.xml");
    private static readonly string Launcher = Path.Combine(LocalRoot, "LMMS-Chinese-Launcher.exe");

    private readonly string package;
    private readonly LmmsInstallation selection;

    internal Installation(string package, LmmsInstallation selection)
    {
        this.package = package;
        this.selection = selection;
    }

    internal static string SuggestedFolder()
    {
        if (File.Exists(ActiveFile))
        {
            string existing = Path.GetDirectoryName((string)Catalog.ReadXml(ActiveFile).Root.Element("executable"));
            if (Directory.Exists(existing))
                return existing;
        }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "LMMS");
    }

    internal InstallResult Apply(Action<string> progress)
    {
        progress("读取基础译文和本地自定义词条…");
        string catalogs = Path.Combine(package, "catalog");
        Catalog baseline = Catalog.Load(Path.Combine(catalogs, "upstream-baseline.ts"));
        Catalog translations = Catalog.Load(Path.Combine(catalogs, "zh_CN.ts"));
        if (baseline.Count == 0 || translations.Count == 0)
            throw new InvalidDataException("汉化包的词条文件为空，请重新解压完整的发布压缩包。");

        string custom = Path.Combine(package, "zh_CN.custom.ts");
        bool customExists = File.Exists(custom);
        if (customExists)
            translations = translations.WithCustomTranslations(Catalog.Load(custom));

        var scanner = new SourceScanner(package, LocalRoot, selection.Folder);
        Audit audit = null;
        string scanFailure = "";
        try
        {
            Catalog current = scanner.ReadVersion(selection.Commit, baseline, progress);
            audit = new Audit(current, baseline, translations);
        }
        catch (Exception error)
        {
            if (!IsScanFailure(error))
                throw;
            scanFailure = error.Message;
        }

        string rawReportId = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" +
            (selection.Commit.Length == 0 ? "unknown" : selection.Commit.Substring(0, 7));
        string reportFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "LMMS 中文补丁报告", rawReportId);
        Directory.CreateDirectory(reportFolder);
        string summary = audit != null ? audit.Summary : "未取得此版本的词条，未汉化数量未知。\n" + scanFailure;
        WriteReport(reportFolder, audit, summary);

        progress("安装语言包并建立快捷方式…");
        string data = Path.Combine(LocalRoot, "languages", Guid.NewGuid().ToString("N"));
        string locales = Path.Combine(data, "locale");
        Directory.CreateDirectory(locales);

        string nativeLocales = Path.Combine(selection.Folder, "data", "locale");
        if (Directory.Exists(nativeLocales))
            CopyLocales(nativeLocales, locales);
        CopyLocales(Path.Combine(package, "locale"), locales);

        string chinese = Path.Combine(locales, "zh_CN.qm");
        if (!File.Exists(chinese))
            throw new FileNotFoundException("发布压缩包缺少 zh_CN.qm。");
        if (customExists)
        {
            string merged = Path.Combine(data, "merged-zh_CN.ts");
            Catalog.Write(merged, translations.Entries, false);
            scanner.Compile(merged, chinese);
            File.Delete(merged);
        }

        string[] shortcuts =
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), ShortcutName),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), ShortcutName)
        };

        WarnIfShortcutBelongsToOtherApp(shortcuts);
        SetChinesePreference();
        ReplaceFile(Launcher, file => File.Copy(Path.Combine(package, "LMMS-Chinese-Setup.exe"), file));
        var settings = new XDocument(new XElement("installation",
            new XElement("executable", selection.Exe), new XElement("languageData", data)));
        ReplaceFile(ActiveFile, settings.Save);
        foreach (string shortcut in shortcuts)
            WriteShortcut(shortcut);

        return new InstallResult { Summary = summary, ReportFolder = reportFolder };
    }

    internal static void Launch()
    {
        XElement entry = Catalog.ReadXml(ActiveFile).Root;
        string exe = (string)entry.Element("executable");
        string data = (string)entry.Element("languageData");
        if (!File.Exists(exe) || String.IsNullOrWhiteSpace(data) ||
            !File.Exists(Path.Combine(data, "locale", "zh_CN.qm")))
        {
            throw new FileNotFoundException("找不到所选 LMMS 或语言包。请重新运行汉化 BAT 选择安装目录。");
        }

        var start = new ProcessStartInfo(exe)
        {
            WorkingDirectory = Path.GetDirectoryName(exe),
            UseShellExecute = false
        };
        start.EnvironmentVariables["LMMS_DATA_DIR"] = data;
        using (Process.Start(start)) { }
    }

    private static bool IsScanFailure(Exception error)
    {
        return error is IOException || error is UnauthorizedAccessException ||
            error is WebException || error is XmlException || error is InvalidOperationException ||
            error is ArgumentException || error is System.ComponentModel.Win32Exception;
    }

    private void WriteReport(string reportFolder, Audit audit, string summary)
    {
        var body = new StringBuilder();
        body.AppendLine("LMMS 简体中文补丁 — 词条扫描");
        body.AppendLine("LMMS 版本　" + selection.Version);
        body.AppendLine("提交号　" + (selection.Commit.Length == 0 ? "未知" : selection.Commit));
        body.AppendLine("补丁统计基准　" + SourceScanner.Baseline);
        body.AppendLine();
        body.AppendLine(summary);
        body.AppendLine();
        body.AppendLine("同一个模块、原文、消歧说明和复数类型算一条。");
        body.AppendLine("扫描范围是 LMMS 源码中的 Qt 词条，包含可选功能。");
        body.AppendLine("预设名、项目轨道名、图片、第三方插件界面不在统计范围内。");
        body.AppendLine("反馈　" + Repository + "/issues/new/choose");
        body.AppendLine("自助补译　" + Repository + "#自助补译");
        File.WriteAllText(Path.Combine(reportFolder, "统计结果.txt"), body.ToString(), Encoding.UTF8);
        if (audit != null && audit.Missing.Length > 0)
            Catalog.Write(Path.Combine(reportFolder, "未翻译.ts"), audit.Missing, true);
    }

    private static void CopyLocales(string from, string to)
    {
        foreach (string path in Directory.GetFiles(from, "*.qm"))
            File.Copy(path, Path.Combine(to, Path.GetFileName(path)), true);
    }

    private void SetChinesePreference()
    {
        string path = selection.PreferenceFile;
        bool exists = File.Exists(path);
        XDocument config = exists ? Catalog.ReadXml(path) : new XDocument(new XElement("lmms"));
        if (config.Root == null || config.Root.Name != "lmms")
            throw new InvalidDataException("原设置文件并非 LMMS 配置。请先在 LMMS 中保存一次设置，再安装汉化。");

        XElement app = config.Root.Element("app");
        if (app != null && (string)app.Attribute("language") == "zh_CN")
            return;

        Process[] running = Process.GetProcessesByName("lmms");
        bool isRunning = running.Length != 0;
        foreach (Process process in running)
            process.Dispose();
        if (isRunning)
            throw new InvalidOperationException("LMMS 正在运行，退出时可能覆盖语言设置。请保存项目并关闭 LMMS，再运行 BAT。");

        if (app == null)
        {
            app = new XElement("app");
            config.Root.Add(app);
        }
        app.SetAttributeValue("language", "zh_CN");

        if (exists)
        {
            string backups = Path.Combine(LocalRoot, "config-backups");
            Directory.CreateDirectory(backups);
            string backup = Path.Combine(backups, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-lmmsrc.xml");
            File.Copy(path, backup);
        }
        ReplaceFile(path, config.Save);
    }

    private static void WarnIfShortcutBelongsToOtherApp(IEnumerable<string> paths)
    {
        foreach (string path in paths.Where(File.Exists))
        {
            WithShortcut(path, link =>
            {
                string target = (string)link.TargetPath ?? "";
                string arguments = (string)link.Arguments ?? "";
                string binary = Path.GetFileName(target);
                string directory = Path.GetFileName(Path.GetDirectoryName(target));
                bool current = NameIs(binary, "LMMS-Chinese-Launcher.exe") &&
                    NameIs(directory, "LMMS-Chinese-Patch") && arguments == "--launch";
                bool previousExe = NameIs(binary, "Start-LMMS-Chinese.exe") && NameIs(directory, "LMMS-Language");
                bool previousScript = NameIs(binary, "wscript.exe") &&
                    arguments.IndexOf(@"\LMMS-Language\Start-LMMS-Chinese.vbs", StringComparison.OrdinalIgnoreCase) >= 0;
                if (current || previousExe || previousScript)
                    return;
                throw new IOException("已存在同名的快捷方式。为保留已有快捷方式，请先给它改名。\n" + path);
            });
        }
    }

    private static bool NameIs(string name, string expected)
    {
        return String.Equals(name, expected, StringComparison.OrdinalIgnoreCase);
    }

    private void WriteShortcut(string path)
    {
        WithShortcut(path, link =>
        {
            link.TargetPath = Launcher;
            link.Arguments = "--launch";
            link.WorkingDirectory = LocalRoot;
            link.IconLocation = selection.Exe + ",0";
            link.Description = "使用简体中文语言包启动 LMMS";
            link.Save();
        });
    }

    private static void WithShortcut(string path, Action<dynamic> use)
    {
        Type shellType = Type.GetTypeFromProgID("WScript.Shell", true);
        object shell = Activator.CreateInstance(shellType);
        object link = null;
        try
        {
            link = ((dynamic)shell).CreateShortcut(path);
            use(link);
        }
        finally
        {
            if (link != null)
                Marshal.FinalReleaseComObject(link);
            Marshal.FinalReleaseComObject(shell);
        }
    }

    private static void ReplaceFile(string destination, Action<string> write)
    {
        string temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            write(temporary);
            if (File.Exists(destination))
                File.Replace(temporary, destination, null);
            else
                File.Move(temporary, destination);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }
}
