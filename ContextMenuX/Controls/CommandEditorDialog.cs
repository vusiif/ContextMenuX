using ContextMenuX.Methods;
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace ContextMenuX.Controls
{
    sealed class CommandEditorDialog : Form
    {
        readonly TextBox command = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill };
        readonly TextBox directory = new TextBox { Dock = DockStyle.Fill };
        readonly TextBox sample = new TextBox { Text = @"C:\示例目录\示例文件.txt", Dock = DockStyle.Fill };
        readonly TextBox sampleDirectory = new TextBox { Text = @"C:\示例目录", Dock = DockStyle.Fill };
        readonly TextBox preview = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill };
        readonly TextBox validation = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill };
        readonly Button browse = new Button { AutoSize = true, Text = AppString.Dialog.Browse };
        readonly Button migrate = new Button { AutoSize = true, Visible = false };
        readonly string launcherPath = Path.Combine(Application.StartupPath, ShellCommand.LauncherFileName);
        string replacementTemplate;
        public string Command { get => command.Text; set => command.Text = value ?? ""; }
        public string WorkingDirectory { get => directory.Text; set => directory.Text = value ?? ""; }
        public bool CommandCanBeEmpty { get; set; }
        public bool ReadOnlyTemplate
        {
            get => command.ReadOnly;
            set { command.ReadOnly = value; browse.Enabled = !value; Inspect(); }
        }
        readonly bool editWorkingDirectory;

        public CommandEditorDialog(string context = null, bool editWorkingDirectory = false)
        {
            this.editWorkingDirectory = editWorkingDirectory;
            Text = AppString.Menu.ChangeCommand;
            Font = SystemFonts.MessageBoxFont;
            StartPosition = FormStartPosition.CenterParent;
            ShowIcon = ShowInTaskbar = MinimizeBox = MaximizeBox = false;
            TopMost = AppConfig.TopMost;
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(680, 590).DpiZoom();
            MinimumSize = Size;
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12.DpiZoom()), ColumnCount = 1, RowCount = 12 };
            Controls.Add(layout);
            Add(layout, new Label { AutoSize = true, MaximumSize = new Size(640.DpiZoom(), 0), Text = "菜单上下文：" + (context ?? "现有菜单（请按实际位置选择占位符）") }, SizeType.AutoSize);
            Add(layout, new Label { AutoSize = true, Text = "完整命令模板（保存此文本；参数保留原有引号）" }, SizeType.AutoSize);
            Add(layout, command, SizeType.Percent, 30);
            var directoryRow = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2 };
            directoryRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            directoryRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            directoryRow.Controls.Add(new Label { AutoSize = true, Text = "工作目录" });
            directoryRow.Controls.Add(directory);
            directoryRow.Visible = editWorkingDirectory;
            Add(layout, directoryRow, SizeType.AutoSize);
            Add(layout, new Label { AutoSize = true, Text = "%1：所选对象；%V：目录上下文。适用性由菜单位置决定，不能任意互换。\n示例替换只显示文本，不执行命令；环境变量和其他占位符保持原样。" }, SizeType.AutoSize);
            Add(layout, new Label { AutoSize = true, Text = "示例对象路径" }, SizeType.AutoSize);
            Add(layout, sample, SizeType.AutoSize);
            Add(layout, new Label { AutoSize = true, Text = "示例目录路径" }, SizeType.AutoSize);
            Add(layout, sampleDirectory, SizeType.AutoSize);
            Add(layout, preview, SizeType.Percent, 25);
            Add(layout, validation, SizeType.Percent, 45);
            var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
            var cancel = new Button { AutoSize = true, Text = ResourceString.Cancel, DialogResult = DialogResult.Cancel };
            var save = new Button { AutoSize = true, Text = ResourceString.OK };
            buttons.Controls.AddRange(new Control[] { cancel, save, browse, migrate });
            Add(layout, buttons, SizeType.AutoSize);
            AcceptButton = save;
            CancelButton = cancel;
            foreach(TextBox box in new[] { command, directory, sample, sampleDirectory }) box.TextChanged += (s, e) => Inspect();
            browse.Click += (s, e) =>
            {
                if(ReadOnlyTemplate) return;
                using(var picker = new OpenFileDialog { Filter = "程序|*.exe;*.com|所有文件|*.*" })
                    if(picker.ShowDialog(this) == DialogResult.OK)
                    {
                        if(!TryReplaceProgram(picker.FileName))
                            AppMessageBox.Show("无法安全分离程序和参数。请先修正命令模板，或转换旧 ShellExecute 命令。");
                    }
            };
            migrate.Click += (s, e) =>
            {
                if(!ReadOnlyTemplate && replacementTemplate != null) Command = replacementTemplate;
            };
            save.Click += (s, e) =>
            {
                if(ReadOnlyTemplate) { DialogResult = DialogResult.OK; return; }
                if(string.IsNullOrWhiteSpace(Command) && !CommandCanBeEmpty)
                {
                    AppMessageBox.Show(AppString.Message.CommandCannotBeEmpty);
                    return;
                }
                if(Command.IndexOfAny(new[] { '\r', '\n', '\0' }) >= 0)
                {
                    AppMessageBox.Show("命令模板不能包含换行或空字符。");
                    return;
                }
                string[] issues = string.IsNullOrWhiteSpace(Command) ? Array.Empty<string>()
                    : InspectCommand(Command, editWorkingDirectory ? WorkingDirectory : null, out _, out _);
                if(issues.Length > 0 && AppMessageBox.Show(string.Join("\n", issues) + "\n\n仍然保存此命令模板？", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                DialogResult = DialogResult.OK;
            };
            Inspect();
        }

        bool TryReplaceProgram(string fileName)
        {
            if(ReadOnlyTemplate) return false;
            if(ShellCommandMigration.TryReadLauncher(Command, out string launcher, out ShellCommand shell))
                Command = CommandTemplate.Compose(launcher, (shell with { FileName = fileName }).Encode());
            else if(string.IsNullOrWhiteSpace(Command)) Command = CommandTemplate.Compose(fileName, "");
            else if(!ShellCommandMigration.TryReadLegacy(Command, out _)
                && CommandTemplate.TrySplit(Command, out _, out string arguments))
                Command = CommandTemplate.Compose(fileName, arguments);
            else return false;
            return true;
        }

        static void Add(TableLayoutPanel panel, Control control, SizeType size, float height = 0)
        {
            int row = panel.Controls.Count;
            panel.RowStyles.Add(new RowStyle(size, height));
            panel.Controls.Add(control, 0, row);
        }

        internal static string[] InspectCommand(string command, string workingDirectory, out string launcher, out ShellCommand shell)
        {
            var issues = CommandTemplate.Inspect(command, workingDirectory);
            if(!ShellCommandMigration.TryReadLauncher(command, out launcher, out shell)) return issues;

            var targetIssues = string.IsNullOrWhiteSpace(shell.FileName)
                ? new[] { "目标不能为空。" }
                : CommandTemplate.Inspect(CommandTemplate.Compose(shell.FileName, shell.Arguments), shell.Directory);
            return issues.Select(issue => "启动器：" + issue)
                .Concat(targetIssues.Select(issue => "ShellExecute 目标：" + issue)).ToArray();
        }

        void Inspect()
        {
            string Preview(string text) => CommandTemplate.Preview(text, sample.Text, sampleDirectory.Text);
            replacementTemplate = null;
            var issues = InspectCommand(Command, editWorkingDirectory ? WorkingDirectory : null, out string launcher, out ShellCommand shell);
            if(shell != null)
            {
                preview.Text = $"目标 {Preview(shell.FileName)}\r\n参数 {Preview(shell.Arguments)}\r\n"
                    + $"工作目录 {Preview(shell.Directory)}\r\n操作 {Preview(shell.Verb)}    窗口样式 {shell.WindowStyle}";
                if(!ReadOnlyTemplate && !string.Equals(launcher, launcherPath, StringComparison.OrdinalIgnoreCase))
                {
                    replacementTemplate = CommandTemplate.Compose(launcherPath, shell.Encode());
                    migrate.Text = "更新启动器路径";
                }
            }
            else
            {
                preview.Text = Preview(Command);
                if(!ReadOnlyTemplate && ShellCommandMigration.TryReadLegacy(Command, out ShellCommand legacy))
                {
                    replacementTemplate = CommandTemplate.Compose(launcherPath, legacy.Encode());
                    migrate.Text = "转换旧 ShellExecute 命令";
                }
            }
            migrate.Visible = replacementTemplate != null;
            validation.Text = issues.Length == 0 ? "静态校验通过：已找到程序。此结果不保证目标程序接受这些参数。" : string.Join(Environment.NewLine, issues);
        }
    }
}
