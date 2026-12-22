using ContextMenuX.Methods;
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace ContextMenuX.Controls
{
    sealed class FileHistoryDialog : Form
    {
        readonly string backups;
        readonly ListView history = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false };
        readonly TextBox details = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false };
        readonly Button restore = new Button { Text = "原位恢复…", AutoSize = true, Enabled = false };
        readonly Button extract = new Button { Text = "提取备份副本…", AutoSize = true, Enabled = false };
        readonly Label count = new Label { AutoSize = true };
        public FileHistoryDialog(string backups)
        {
            this.backups = backups;
            Text = "文件、目录与快捷方式操作历史";
            Font = SystemFonts.MessageBoxFont;
            TopMost = AppConfig.TopMost;
            StartPosition = FormStartPosition.CenterParent;
            ShowIcon = ShowInTaskbar = false;
            ClientSize = new Size(900, 520).DpiZoom();
            MinimumSize = new Size(700, 420).DpiZoom();
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12.DpiZoom()), ColumnCount = 1, RowCount = 5 };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 45));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(new Label { AutoSize = true, Text = "列出已接入保护的文件/目录操作。原位恢复核对保存的现场，外部修改或新增内容时拒绝覆盖。\n目录失败时请提取副本，不自动覆盖恢复；不还原 ACL，也不执行文件。恢复后请刷新页面。" }, 0, 0);
            layout.Controls.Add(history, 0, 1);
            layout.Controls.Add(details, 0, 2);
            layout.Controls.Add(count, 0, 3);
            foreach(var column in new[] { ("时间", 150), ("操作", 180), ("状态", 90), ("条目数", 70), ("备份文件", 380) }) history.Columns.Add(column.Item1, column.Item2.DpiZoom());
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
            var close = new Button { Text = "关闭", DialogResult = DialogResult.Cancel, AutoSize = true };
            var refresh = new Button { Text = "刷新", AutoSize = true };
            buttons.Controls.AddRange(new Control[] { close, restore, extract, refresh });
            layout.Controls.Add(buttons, 0, 4);
            Controls.Add(layout);
            CancelButton = close;
            refresh.Click += (s, e) => Reload();
            history.SelectedIndexChanged += (s, e) => SelectEntry();
            restore.Click += (s, e) =>
            {
                string selected = Selected;
                if(selected == null) return;
                if(AppMessageBox.Show("将还原此操作涉及的文件内容、存在状态、属性和时间，包括 desktop.ini。\n不覆盖外部修改，不还原 ACL；失败可能保留部分结果。\n请先关闭相关文件，确认继续？", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                try
                {
                    string receipt = new FileOperations(backups).Restore(selected);
                    Reload();
                    AppMessageBox.Show(ResultMessage(receipt), MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch(Exception error)
                {
                    Reload();
                    AppMessageBox.Show("恢复未完成。\r\n" + error.Message);
                }
            };
            extract.Click += (s, e) =>
            {
                if(Selected == null) return;
                using(var input = new InputDialog { Title = "提取到尚不存在的新目录（不执行文件）", Text = Path.Combine(AppConfig.BackupDir, "Extracted-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")) })
                {
                    if(input.ShowDialog(this) != DialogResult.OK) return;
                    try { new FileOperations(backups).Extract(Selected, input.Text); AppMessageBox.Show("备份副本已提取：\n" + input.Text, MessageBoxButtons.OK, MessageBoxIcon.Information); }
                    catch(Exception error) { AppMessageBox.Show(error.Message); }
                }
            };
            Reload();
        }
        string Selected => history.SelectedItems.Count == 1 ? history.SelectedItems[0].Tag as string : null;
        static string ResultMessage(string receipt) => receipt == null
            ? "文件或目录已与快照一致，本次未写入。" : "文件恢复完成，请刷新菜单页面。";
        void Reload()
        {
            history.Items.Clear();
            details.Clear();
            restore.Enabled = extract.Enabled = false;
            try
            {
                if(Directory.Exists(backups)) foreach(string file in Directory.GetFiles(backups, "*.files.json").OrderByDescending(f => f, StringComparer.OrdinalIgnoreCase))
                {
                    var row = new ListViewItem();
                    try
                    {
                        var info = FileOperations.Inspect(file);
                        row.Text = info.CreatedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
                        row.SubItems.AddRange(new[] { OperationText(info.Operation), StateText(FileOperations.Status(file)), info.Before.Length.ToString(), file });
                        row.Tag = file;
                    }
                    catch(Exception error) { row.Text = Path.GetFileName(file); row.SubItems.AddRange(new[] { "校验失败", "不可恢复", "", error.Message }); row.ForeColor = Color.Firebrick; }
                    history.Items.Add(row);
                }
                count.Text = "快照数量：" + history.Items.Count;
                if(history.Items.Count > 0) history.Items[0].Selected = true;
            }
            catch(Exception error) { count.Text = "读取失败：" + error.Message; }
        }
        void SelectEntry()
        {
            restore.Enabled = extract.Enabled = false;
            if(Selected == null) { details.Text = "无有效快照。"; return; }
            try
            {
                var info = FileOperations.Inspect(Selected);
                string status = FileOperations.Status(Selected);
                extract.Enabled = true;
                restore.Enabled = FileOperations.CanRestore(Selected);
                details.Text = "操作：" + OperationText(info.Operation) + "\r\n记录状态：" + StateText(status) + "\r\n快照：" + Selected + "\r\n\r\n修改前文件：\r\n"
                    + string.Join("\r\n", info.Before.Select(f => f.Path + (f.Exists ? "  [" + (f.IsDirectory ? "目录" : f.Data.Length + " bytes") + "; " + f.Attributes + "]" : "  [不存在]")));
            }
            catch(Exception error) { details.Text = error.Message; }
        }
        static string OperationText(string operation)
        {
            if(operation?.StartsWith("Restore: ", StringComparison.Ordinal) == true) return "恢复：" + OperationText(operation.Substring(9));
            return operation switch
            {
                "SendTo.Name" => "发送到：名称", "SendTo.Visibility" => "发送到：显示状态", "SendTo.Icon" => "发送到：图标",
                "SendTo.Delete" => "发送到：删除", "SendTo.Create" => "发送到：新建", "WinX.Name" => "WinX：名称",
                "WinX.Delete" => "WinX：删除", "WinX.Create" => "WinX：新建", "WinX.Visibility" => "WinX：显示状态", "WinX.ChangeGroup" => "WinX：换组",
                "WinX.Reorder" => "WinX：排序", "Shortcut.Command" => "快捷方式：命令", "Shortcut.Administrator" => "快捷方式：管理员标志",
                "Directory.Delete" => "目录：删除", "Directory.Attributes" => "目录：显示/属性", "Directory.Move" => "目录：改名/移动",
                "Directory.ReplaceDefault" => "目录：恢复默认", "Directory.CreateGroup" => "WinX：新建组",
                "Language.Update" => "语言文件：下载更新", "Language.Translate" => "语言文件：翻译保存",
                _ => operation ?? "未知"
            };
        }
        static string StateText(string state) => state switch
        { "Completed" => "已完成", "Failed" => "失败 / 可能部分完成", "Prepared" => "已准备 / 未确认完成", _ => "未知 / 需核对" };
    }
}
