using ContextMenuX.Controls.Interfaces;
using ContextMenuX.Methods;
using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace ContextMenuX.Controls
{
    sealed class WinXGroupItem : FoldGroupItem, IChkVisibleItem, ICancelableDeleteItem, ITsiTextItem
    {
        public WinXGroupItem(string groupPath) : base(groupPath, ObjectPath.PathType.Directory)
        {
            InitializeComponents();
            this.Text = ItemText;
        }

        public bool ItemVisible
        {
            get => (File.GetAttributes(GroupPath) & FileAttributes.Hidden) != FileAttributes.Hidden;
            set
            {
                FileAttributes attributes = File.GetAttributes(GroupPath);
                if(value) attributes &= ~FileAttributes.Hidden;
                else attributes |= FileAttributes.Hidden;
                GuardedFiles.History.SetDirectoryAttributes(WinXList.WinXPath, GroupPath, attributes);
                if(Directory.GetFiles(GroupPath).Length > 0) ExplorerRestarter.Show();
            }
        }

        public string ItemText
        {
            get => Path.GetFileName(GroupPath);
            set
            {
                string newPath = $@"{WinXList.WinXPath}\{ObjectPath.RemoveIllegalChars(value)}";
                string previous = GroupPath;
                GuardedFiles.History.MoveDirectory(WinXList.WinXPath, previous, newPath);
                this.GroupPath = newPath;
                this.Text = Path.GetFileName(newPath);
                if(Parent is WinXList list)
                    foreach(WinXItem item in list.Controls.OfType<WinXItem>().Where(item => item.FoldGroupItem == this))
                        item.FilePath = Path.Combine(newPath, Path.GetFileName(item.FilePath));
                ExplorerRestarter.Show();
            }
        }

        public VisibleCheckBox ChkVisible { get; set; }
        public DeleteMeMenuItem TsiDeleteMe { get; set; }
        public ChangeTextMenuItem TsiChangeText { get; set; }
        readonly ToolStripMenuItem TsiRestoreDefault = new ToolStripMenuItem(AppString.Menu.RestoreDefault);
        internal Func<bool> ConfirmDelete { get; set; } = () => AppMessageBox.Show("将删除整个 WinX 组，操作前会保存目录和文件快照。是否继续？", MessageBoxButtons.YesNo) == DialogResult.Yes;

        private string DefaultGroupPath => $@"{WinXList.DefaultWinXPath}\{ItemText}";

        private void InitializeComponents()
        {
            ChkVisible = new VisibleCheckBox(this);
            this.SetCtrIndex(ChkVisible, 1);
            TsiDeleteMe = new DeleteMeMenuItem(this);
            TsiChangeText = new ChangeTextMenuItem(this);
            this.ContextMenuStrip.Items.AddRange(new ToolStripItem[] { new ToolStripSeparator(),
                TsiChangeText, TsiRestoreDefault, new ToolStripSeparator(), TsiDeleteMe });
            this.ContextMenuStrip.Opening += (sender, e) => TsiRestoreDefault.Enabled = Directory.Exists(DefaultGroupPath);
            TsiRestoreDefault.Click += (sender, e) => { try { RestoreDefault(); } catch(Exception error) { AppMessageBox.Show(error.Message); } };
        }

        private void RestoreDefault()
        {
            if(AppMessageBox.Show(AppString.Message.RestoreDefault, MessageBoxButtons.OKCancel) == DialogResult.OK)
            {
                GuardedFiles.History.ReplaceDirectory(WinXList.WinXPath, GroupPath, DefaultGroupPath);
                WinXList list = (WinXList)this.Parent;
                list.ClearItems();
                list.LoadItems();
                ExplorerRestarter.Show();
            }
        }

        public void DeleteMe()
        {
            TryDelete();
        }

        public bool TryDelete()
        {
            if(!ConfirmDelete()) return false;
            GuardedFiles.History.DeleteDirectory(WinXList.WinXPath, GroupPath);
            if(Parent is WinXList list)
            {
                foreach(WinXItem item in list.Controls.OfType<WinXItem>().Where(item => item.FoldGroupItem == this).ToArray())
                { list.Controls.Remove(item); item.ShellLink?.Dispose(); item.Dispose(); }
            }
            ExplorerRestarter.Show();
            return true;
        }
    }
}
