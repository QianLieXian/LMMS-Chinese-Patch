using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class Program
{
    private const string Title = "LMMS 简体中文";

    [STAThread]
    private static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        try
        {
            if (args.Length == 1 && args[0] == "--launch")
            {
                Installation.Launch();
                return 0;
            }
            using (var guard = new Mutex(false, @"Local\LMMS-Chinese-Patch-Installer"))
            {
                bool acquired;
                try { acquired = guard.WaitOne(0); }
                catch (AbandonedMutexException) { acquired = true; }
                if (!acquired)
                {
                    MessageBox.Show("已有一个汉化安装窗口，请先完成或关闭它。", Title);
                    return 1;
                }
                try { return RunInstaller(); }
                finally { guard.ReleaseMutex(); }
            }
        }
        catch (Exception error)
        {
            ShowError(error);
            return 1;
        }
    }

    private static int RunInstaller()
    {
        string package = AppDomain.CurrentDomain.BaseDirectory;
        if (!File.Exists(Path.Combine(package, "catalog", "zh_CN.ts")))
            throw new FileNotFoundException("请先解压整个发布 ZIP，再双击里面的 BAT。");

        LmmsInstallation selection = PickFolder();
        if (selection == null)
            return 0;
        DialogResult confirm = MessageBox.Show(
            "将安装简体中文，扫描此版本的界面词条，并在桌面和开始菜单创建「LMMS 简体中文」。\n\n" +
            selection.Version + "\n" + selection.Folder,
            Title, MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
        if (confirm != DialogResult.OK)
            return 0;

        var installation = new Installation(package, selection);
        using (var form = NewForm("正在安装 LMMS 简体中文", 520, 126))
        {
            var label = new Label { Left = 18, Top = 20, Width = 480, Height = 30, Text = "正在准备…" };
            var bar = new ProgressBar { Left = 18, Top = 61, Width = 476, Height = 18, Style = ProgressBarStyle.Marquee };
            form.Controls.AddRange(new Control[] { label, bar });
            form.ControlBox = false;
            InstallResult result = null;
            Exception problem = null;
            form.Shown += async delegate
            {
                IProgress<string> progress = new Progress<string>(text => label.Text = text);
                try
                {
                    result = await Task.Run(() => installation.Apply(progress.Report));
                }
                catch (Exception error)
                {
                    problem = error;
                }
                finally
                {
                    form.Close();
                }
            };
            form.ShowDialog();
            if (problem != null)
                throw problem;

            ShowResult(selection, result);
        }
        return 0;
    }

    private static LmmsInstallation PickFolder()
    {
        LmmsInstallation result = null;
        using (var form = NewForm("选择 LMMS 安装目录", 620, 156))
        {
            var prompt = new Label
            {
                Left = 18, Top = 16, Width = 574,
                Text = "选择或输入包含 lmms.exe 的 LMMS 安装文件夹。"
            };
            var path = new TextBox
            {
                Left = 18, Top = 46, Width = 477, Text = Installation.SuggestedFolder()
            };
            var browse = new Button { Left = 507, Top = 43, Width = 93, Height = 28, Text = "浏览…" };
            browse.Click += delegate
            {
                using (var folders = new FolderBrowserDialog())
                {
                    folders.Description = prompt.Text;
                    folders.SelectedPath = Directory.Exists(path.Text) ? path.Text : "";
                    folders.ShowNewFolderButton = false;
                    if (folders.ShowDialog(form) == DialogResult.OK)
                        path.Text = folders.SelectedPath;
                }
            };
            var confirm = new Button { Left = 401, Top = 99, Width = 96, Height = 30, Text = "下一步" };
            confirm.Click += delegate
            {
                try
                {
                    result = new LmmsInstallation(path.Text.Trim().Trim('"'));
                    form.DialogResult = DialogResult.OK;
                }
                catch (Exception error)
                {
                    ShowError(error);
                }
            };
            var cancel = new Button
            {
                Left = 504, Top = 99, Width = 96, Height = 30,
                Text = "取消", DialogResult = DialogResult.Cancel
            };
            form.Controls.AddRange(new Control[] { prompt, path, browse, confirm, cancel });
            form.AcceptButton = confirm;
            form.CancelButton = cancel;
            return form.ShowDialog() == DialogResult.OK ? result : null;
        }
    }

    private static void ShowResult(LmmsInstallation selected, InstallResult result)
    {
        using (var form = NewForm("LMMS 简体中文安装完成", 660, 350))
        {
            var heading = new Label
            {
                Left = 20, Top = 18, Width = 610, Height = 45,
                Text = "已创建桌面和开始菜单快捷方式。\nLMMS " + selected.Version
            };
            var details = new TextBox
            {
                Left = 20, Top = 67, Width = 618, Height = 194, Multiline = true, ReadOnly = true,
                ScrollBars = ScrollBars.Vertical, Text = result.Summary.Replace("\n", Environment.NewLine)
            };
            var actions = new FlowLayoutPanel { Left = 17, Top = 280, Width = 628, Height = 52 };
            AddAction(actions, "启动 LMMS", Installation.Launch);
            AddAction(actions, "打开报告", () => Open(result.ReportFolder));
            AddAction(actions, "提交 Issue", () => Open(Installation.Repository + "/issues/new/choose"));
            AddAction(actions, "自助补译教程", () => Open(Installation.Repository + "#自助补译"));
            AddAction(actions, "关闭", form.Close);
            form.Controls.AddRange(new Control[] { heading, details, actions });
            form.ShowDialog();
        }
    }

    private static Form NewForm(string title, int width, int height)
    {
        return new Form
        {
            Text = title,
            ClientSize = new Size(width, height),
            StartPosition = FormStartPosition.CenterScreen,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MinimizeBox = false,
            MaximizeBox = false,
            AutoScaleMode = AutoScaleMode.Dpi
        };
    }

    private static void AddAction(FlowLayoutPanel panel, string text, Action action)
    {
        var button = new Button { Text = text, AutoSize = true, MinimumSize = new Size(100, 31) };
        button.Click += delegate
        {
            try { action(); }
            catch (Exception error) { ShowError(error); }
        };
        panel.Controls.Add(button);
    }

    private static void Open(string path)
    {
        using (Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })) { }
    }

    private static void ShowError(Exception error)
    {
        MessageBox.Show(error.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
    }
}
