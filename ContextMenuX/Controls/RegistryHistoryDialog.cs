using ContextMenuX.Methods;
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace ContextMenuX.Controls
{
    sealed class RegistryHistoryDialog : Form
    {
        readonly string backupDirectory;
        readonly ListView history = new ListView { Dock = DockStyle.Fill, View = View.Details,
            FullRowSelect = true, MultiSelect = false, HideSelection = false };
        readonly TextBox details = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true,
            ScrollBars = ScrollBars.Both, WordWrap = false };
        readonly Label count = new Label { AutoSize = true };
        readonly Button restore = new Button { AutoSize = true, Text = "恢复到新位置…", Enabled = false };
        readonly Button restoreOriginal = new Button { AutoSize = true, Text = "恢复到原位置…", Enabled = false };

        public RegistryHistoryDialog(string backupDirectory)
        {
            this.backupDirectory = Path.GetFullPath(backupDirectory);
            Text = "注册表操作历史与数据恢复";
            Font = SystemFonts.MessageBoxFont;
            StartPosition = FormStartPosition.CenterParent;
            TopMost = AppConfig.TopMost;
            ShowIcon = ShowInTaskbar = MinimizeBox = false;
            ClientSize = new Size(960, 570).DpiZoom();
            MinimumSize = new Size(700, 420).DpiZoom();
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12.DpiZoom()), ColumnCount = 1, RowCount = 5 };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 60));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 40));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(new Label { AutoSize = true, Text = "列出本程序已保存的树级与单值快照。树恢复要求新目标；单值还原会核对当前值，不覆盖外部修改。\n恢复不还原权限。状态来自旁置记录，缺失或中断状态不代表完成，恢复前请核对实际菜单。" }, 0, 0);
            layout.Controls.Add(history, 0, 1);
            layout.Controls.Add(details, 0, 2);
            layout.Controls.Add(count, 0, 3);
            var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
            var close = new Button { AutoSize = true, Text = "关闭", DialogResult = DialogResult.Cancel };
            var refresh = new Button { AutoSize = true, Text = AppString.ToolBar.Refresh };
            var import = new Button { AutoSize = true, Text = "选择其他快照…" };
            buttons.Controls.AddRange(new Control[] { close, restoreOriginal, restore, import, refresh });
            layout.Controls.Add(buttons, 0, 4);
            Controls.Add(layout);
            CancelButton = close;
            foreach(var column in new[] { ("时间", 145), ("操作", 90), ("记录状态", 110), ("视图", 70), ("源位置", 320), ("目标位置", 320) })
                history.Columns.Add(column.Item1, column.Item2.DpiZoom());
            history.SelectedIndexChanged += (sender, e) => SelectEntry();
            refresh.Click += (sender, e) => ReloadHistory();
            import.Click += (sender, e) =>
            {
                using(var picker = new OpenFileDialog { Title = "选择注册表数据快照", Filter = "Registry snapshot|*.registry.json" })
                {
                    if(Directory.Exists(this.backupDirectory)) picker.InitialDirectory = this.backupDirectory;
                    if(picker.ShowDialog(this) != DialogResult.OK) return;
                    var entry = AddEntry(picker.FileName);
                    entry.Selected = true;
                    entry.EnsureVisible();
                }
            };
            restore.Click += (sender, e) => Restore(false);
            restoreOriginal.Click += (sender, e) => Restore(true);
            ReloadHistory();
        }

        void ReloadHistory()
        {
            history.Items.Clear();
            details.Clear();
            restore.Enabled = restoreOriginal.Enabled = false;
            try
            {
                if(Directory.Exists(backupDirectory))
                    foreach(string file in Directory.EnumerateFiles(backupDirectory, "*.registry.json")
                        .OrderByDescending(file => Path.GetFileName(file), StringComparer.OrdinalIgnoreCase)) AddEntry(file);
                count.Text = history.Items.Count == 0 ? "尚无注册表快照。文件操作目前不在此列表中。" : "快照数量：" + history.Items.Count;
                if(history.Items.Count > 0) history.Items[0].Selected = true;
            }
            catch(Exception exception) { count.Text = "无法读取历史目录：" + exception.Message; }
        }

        ListViewItem AddEntry(string file)
        {
            var entry = new ListViewItem();
            try
            {
                RegistryBackupInfo info = RegistryTreeOperations.InspectBackup(file);
                entry.Tag = info;
                entry.Text = info.CreatedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
                entry.SubItems.AddRange(new[] { OperationText(info.Operation), StateText(info.State), info.View.ToString(), info.Source ?? "", info.Destination ?? "" });
            }
            catch(Exception exception)
            {
                entry.Text = Path.GetFileName(file);
                entry.SubItems.AddRange(new[] { "不可恢复", "校验或读取失败", "", file, exception.Message });
                entry.Tag = "快照无法读取，未允许恢复。\r\n" + file + "\r\n" + exception.Message;
                entry.ForeColor = Color.Firebrick;
            }
            history.Items.Add(entry);
            return entry;
        }

        void SelectEntry()
        {
            RegistryBackupInfo info = Selected;
            restore.Enabled = info?.CanCopy == true;
            restoreOriginal.Text = info?.SnapshotKind == "CreatedTree" ? "撤销新建菜单…" : "恢复到原位置…";
            restoreOriginal.Enabled = info?.CanRestoreOriginal == true;
            if(info == null)
            {
                details.Text = history.SelectedItems.Count == 0 ? "" : history.SelectedItems[0].Tag?.ToString();
                return;
            }
            details.Text = "快照：" + info.FilePath + "\r\n操作：" + OperationText(info.Operation)
                + "\r\n记录状态：" + StateText(info.State) + "\r\n源位置：" + info.Source
                + "\r\n目标位置：" + info.Destination + "\r\n注册表视图：" + info.View
                + (info.SnapshotKind == "Value" ? "\r\n单值名称：" + (info.ValueName.Length == 0 ? "(默认)" : info.ValueName)
                    + "\r\n修改前：" + (info.HasOriginalValue ? "有此值；原位还原将恢复原数据和类型。" : "无此值；原位还原将移除此值，保留其他值和键。") : "")
                + (info.SnapshotKind == "CreatedTree" ? "\r\n创建前：目标不存在。撤销将删除未被改变的新菜单；复制到新位置使用创建计划中的数据。"
                    + "\r\n自动撤销还需要校验创建完成记录及当前数据/权限。" : "")
                + "\r\n数据与 SHA256 校验通过；状态文件不包含在此校验中。"
                + (info.State != "Completed" && !restoreOriginal.Enabled
                    ? "\r\n未确认操作已完成，无法原位恢复。请核对现场和操作历史。"
                    : "")
                + (info.State == "Failed" && info.SnapshotKind == "Value" && restoreOriginal.Enabled
                    ? "\r\n原操作失败，可能已写入。请核对来源，只有当前值仍匹配计划结果才会执行还原。"
                    : "")
                + (string.IsNullOrEmpty(info.RelatedFileBackup) ? "" : "\r\n关联文件快照（独立校验和恢复）：" + info.RelatedFileBackup
                    + "\r\n请先撤销注册表菜单，再从文件历史核对恢复脚本。撤销菜单不会自动恢复文件。")
                + (string.IsNullOrEmpty(info.Error) ? "" : "\r\n记录的错误：" + info.Error);
        }

        RegistryBackupInfo Selected => history.SelectedItems.Count == 1 ? history.SelectedItems[0].Tag as RegistryBackupInfo : null;

        void Restore(bool original)
        {
            RegistryBackupInfo info = Selected;
            if(info == null) return;
            try
            {
                string destination = info.Source;
                if(!original)
                {
                    using(var input = new InputDialog { Title = "恢复到新的物理注册表位置", Text = @"HKCU\Software\ContextMenuX\Recovered\" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") })
                    {
                        if(input.ShowDialog(this) != DialogResult.OK) return;
                        destination = input.Text;
                    }
                }
                string condition = info.SnapshotKind == "CreatedTree" && original
                    ? "将删除此记录创建的新菜单；要求数据和权限仍匹配创建完成记录。撤销删除会另存数据快照。"
                        + (string.IsNullOrEmpty(info.RelatedFileBackup) ? "" : "\r\n关联脚本不会自动恢复，请随后在文件历史中单独核对恢复。")
                    : info.SnapshotKind == "Value" && original
                    ? "只还原这个值，要求当前值仍匹配此操作的保存结果；其他值和键保持不变。"
                    : "目标项必须不存在，不覆盖已有数据。";
                if(AppMessageBox.Show("恢复以下位置：\r\n" + destination + "\r\n视图：" + info.View
                    + (info.SnapshotKind == "Value" ? "\r\n值：" + (info.ValueName.Length == 0 ? "(默认)" : info.ValueName) : "")
                    + "\r\n" + condition + "\r\n不恢复 Owner/DACL。写入菜单路径可能立即影响资源管理器。\r\n是否继续？", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                CheckSelection(info, original, destination);
                var operations = new RegistryTreeOperations(backupDirectory, info.View);
                string receipt;
                if(info.SnapshotKind == "CreatedTree" && original) receipt = operations.UndoCreation(info.FilePath);
                else if(info.SnapshotKind == "Value")
                {
                    receipt = original ? operations.RestoreValue(info.FilePath)
                        : operations.RestoreValueToNewKey(info.FilePath, destination);
                }
                else receipt = operations.RestoreData(info.FilePath, destination);
                ReloadHistory();
                AppMessageBox.Show(ResultMessage(info.SnapshotKind == "CreatedTree" && original, receipt) + "\r\n" + destination,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch(Exception exception)
            {
                ReloadHistory();
                AppMessageBox.Show("恢复未完成。\r\n" + exception.Message);
            }
        }

        static void CheckSelection(RegistryBackupInfo selected, bool original, string destination)
        {
            var current = RegistryTreeOperations.InspectBackup(selected.FilePath);
            if(current.Checksum != selected.Checksum || current.State != selected.State)
                throw new IOException("快照或记录状态已变化，请重新选择。");
            if(original ? !current.CanRestoreOriginal : !current.CanCopy)
                throw new IOException("此记录不支持所选恢复方式，请核对操作历史。");
            if(!original) RegistryTreeOperations.CheckCopyTarget(current, destination);
        }

        static string ResultMessage(bool undo, string receipt) => receipt == null
            ? (undo ? "原菜单已不存在，本次未删除任何项。" : "当前值已与快照一致，本次未写入。")
            : (undo ? "新建菜单已撤销。" : "数据恢复完成。");

        static string OperationText(string operation) => operation switch
        { "Copy" => "复制", "Move" => "移动", "Delete" => "删除", "RestoreData" => "恢复数据", "CreateTree" => "新建菜单",
            "SetValue" => "写入单值", "DeleteValue" => "删除单值", "RestoreValue" => "还原单值", "RestoreValueData" => "恢复单值副本", _ => operation ?? "未知" };
        static string StateText(string state) => state switch
        { "Prepared" => "已准备 / 未确认完成", "DestinationVerified" => "目标已校验 / 未确认完成", "Completed" => "已完成", "Failed" => "失败 / 可能部分完成", _ => "未知 / 需核对" };
    }
}
