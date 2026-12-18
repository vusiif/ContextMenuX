using ContextMenuX.Controls;
using ContextMenuX.Methods;
using System;
using System.IO;
using System.Windows.Forms;

namespace ContextMenuX.Controls.Interfaces
{
    interface ITsiDeleteItem
    {
        DeleteMeMenuItem TsiDeleteMe { get; set; }
        void DeleteMe();
    }

    interface ITsiRegDeleteItem : ITsiDeleteItem
    {
        string Text { get; }
        string RegPath { get; }
        void AfterDelete() { }
    }

    interface ICancelableDeleteItem : ITsiDeleteItem
    {
        bool TryDelete();
    }

    sealed class DeleteMeMenuItem : ToolStripMenuItem
    {
        internal static bool TryDeleteRegistry(ITsiRegDeleteItem item, Func<string, bool> confirm)
        {
            var row = (MyListItem)item;
            Control parent = row.Parent;
            string selected = item.RegPath;
            if(string.IsNullOrEmpty(selected)) throw new IOException("找不到选中的注册项，请刷新后重试。");
            var extension = item as ShellExItem;
            string stamp = (item as IBtnShowMenuItem)?.BtnShowMenu?.LoadedStamp;
            if(stamp == string.Empty) throw new IOException("加载时未能核对该菜单数据或权限，请刷新后重试。");
            Action delete = RegistryEx.PrepareDeletion(selected, stamp, extension?.Guid, extension?.RequireDefault == true, out string physical);
            var conflict = item is ShellNewItem ? RegistryEx.CompareShellNew(selected) : null;
            string preview = conflict == null ? "" : conflict.Report + "\r\n\r\n";
            if(!confirm(preview + "将删除以下注册表项及其子项\r\n" + physical +
                "\r\n\r\n删除前会保存数据快照。恢复数据时不会自动还原权限。\r\n是否继续？")) return false;
            if(item is StoreShellItem { IsPublic: true } && !confirm(AppString.Message.ConfirmDeleteReferenced)) return false;
            void CheckRow()
            {
                if(row.IsDisposed || row.Parent != parent || item.RegPath != selected)
                    throw new IOException("选中的项目已变化，请刷新后重试。");
            }
            CheckRow();
            if(AppConfig.AutoBackup)
            {
                string date = DateTime.Today.ToString("yyyy-MM-dd");
                string time = DateTime.Now.ToString("HH.mm.ss") + "-" + Guid.NewGuid().ToString("N");
                string filePath = $@"{AppConfig.BackupDir}\{date}\{ObjectPath.RemoveIllegalChars(item.Text)} - {time}.reg";
                Directory.CreateDirectory(Path.GetDirectoryName(filePath));
                ExternalProgram.ExportRegistry(physical, filePath);
                CheckRow();
            }
            conflict?.VerifyOther();
            delete();
            item.AfterDelete();
            return true;
        }

        public DeleteMeMenuItem(ITsiDeleteItem item) : base(AppString.Menu.Delete)
        {
            this.Click += (sender, e) =>
            {
                MyListItem listItem = (MyListItem)item;
                if(listItem.IsDisposed || listItem.Parent is not MyList list) return;
                int index = list.GetItemIndex(listItem);
                if(index == list.Controls.Count - 1) index--;
                try
                {
                    if(item is ITsiRegDeleteItem regItem)
                    {
                        if(!TryDeleteRegistry(regItem, text => AppMessageBox.Show(text, MessageBoxButtons.YesNo) == DialogResult.Yes)) return;
                    }
                    else if(item is ICancelableDeleteItem cancelable)
                    {
                        if(!cancelable.TryDelete()) return;
                    }
                    else
                    {
                        if(AppMessageBox.Show(item is SendToItem || item is WinXItem
                            ? "删除前将备份文件和 desktop.ini，可在设置页查看文件历史与恢复。是否继续？" : AppString.Message.ConfirmDeletePermanently,
                            MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                        if(listItem.IsDisposed || listItem.Parent != list) return;
                        item.DeleteMe();
                    }
                }
                catch(Exception exception)
                {
                    if(exception is FileOperationException) this.Enabled = false;
                    AppMessageBox.Show("删除未完成，请刷新核对实际状态和操作历史。\r\n" + exception.Message);
                    return;
                }
                list.Controls.Remove(listItem);
                if(index >= 0 && index < list.Controls.Count) list.Controls[index].Focus();
                listItem.Dispose();
            };
        }
    }
}
