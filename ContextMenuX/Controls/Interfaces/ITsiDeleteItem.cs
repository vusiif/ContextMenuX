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
    }

    interface ICancelableDeleteItem : ITsiDeleteItem
    {
        bool TryDelete();
    }

    sealed class DeleteMeMenuItem : ToolStripMenuItem
    {
        public DeleteMeMenuItem(ITsiDeleteItem item) : base(AppString.Menu.Delete)
        {
            this.Click += (sender, e) =>
            {
                MyListItem listItem = (MyListItem)item;
                MyList list = (MyList)listItem.Parent;
                int index = list.GetItemIndex(listItem);
                if(index == list.Controls.Count - 1) index--;
                try
                {
                    if(item is ITsiRegDeleteItem regItem)
                    {
                        string selectedPath = regItem.RegPath;
                        if(AppMessageBox.Show("将删除以下注册表项及其子项\r\n" + selectedPath +
                            "\r\n\r\n删除前会保存数据快照。恢复数据时不会自动还原权限。\r\n是否继续？",
                            MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                        if(AppConfig.AutoBackup)
                        {
                            string date = DateTime.Today.ToString("yyyy-MM-dd");
                            string time = DateTime.Now.ToString("HH.mm.ss") + "-" + Guid.NewGuid().ToString("N");
                            string filePath = $@"{AppConfig.BackupDir}\{date}\{ObjectPath.RemoveIllegalChars(regItem.Text)} - {time}.reg";
                            Directory.CreateDirectory(Path.GetDirectoryName(filePath));
                            ExternalProgram.ExportRegistry(selectedPath, filePath);
                        }
                        if(listItem.IsDisposed || listItem.Parent != list || regItem.RegPath != selectedPath)
                            throw new IOException("选中的项目已变化，请刷新后重试。");
                    }
                    else if(!(item is ICancelableDeleteItem) && AppMessageBox.Show(item is SendToItem || item is WinXItem
                        ? "删除前将备份文件和 desktop.ini，可在设置页查看文件历史与恢复。是否继续？" : AppString.Message.ConfirmDeletePermanently,
                        MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                    if(item is ICancelableDeleteItem cancelable)
                    {
                        if(!cancelable.TryDelete()) return;
                    }
                    else item.DeleteMe();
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
