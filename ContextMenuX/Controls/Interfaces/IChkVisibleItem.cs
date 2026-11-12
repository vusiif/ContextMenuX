using ContextMenuX.Controls;
using ContextMenuX.Methods;
using System;

namespace ContextMenuX.Controls.Interfaces
{
    interface IChkVisibleItem
    {
        bool ItemVisible { get; set; }
        VisibleCheckBox ChkVisible { get; set; }
    }

    sealed class VisibleCheckBox : MyCheckBox
    {
        public VisibleCheckBox(IChkVisibleItem item)
        {
            MyListItem listItem = (MyListItem)item;
            listItem.AddCtr(this);
            this.CheckChanged += () =>
            {
                bool previous = !this.Checked;
                try
                {
                    item.ItemVisible = this.Checked;
                    this.SetCheckedWithoutNotify(item.ItemVisible);
                }
                catch(Exception exception)
                {
                    if(exception is RegistryOperationException || exception is FileOperationException) this.Enabled = false;
                    this.SetCheckedWithoutNotify(previous);
                    try { this.SetCheckedWithoutNotify(item.ItemVisible); }
                    catch(Exception readException)
                    {
                        System.Diagnostics.Trace.WriteLine(readException);
                        this.Enabled = false;
                    }
                    AppMessageBox.Show("操作未完成，请刷新核对实际状态。\r\n" + exception.Message);
                }
            };
            listItem.ParentChanged += (sender, e) =>
            {
                if(listItem.IsDisposed) return;
                if(listItem.Parent == null) return;
                this.SetCheckedWithoutNotify(item.ItemVisible);
                if(listItem is FoldSubItem subItem && subItem.FoldGroupItem != null) return;
                if(listItem.FindForm() is ShellStoreDialog.ShellStoreForm) return;
                if(AppConfig.HideDisabledItems) listItem.Visible = this.Checked;
            };
        }
    }
}
