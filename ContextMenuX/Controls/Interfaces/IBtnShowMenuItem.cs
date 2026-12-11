using ContextMenuX.Controls;
using ContextMenuX.Methods;
using System.Windows.Forms;

namespace ContextMenuX.Controls.Interfaces
{
    interface IBtnShowMenuItem
    {
        ContextMenuStrip ContextMenuStrip { get; set; }
        MenuButton BtnShowMenu { get; set; }
    }

    sealed class MenuButton : PictureButton
    {
        public MenuButton(IBtnShowMenuItem item) : base(AppImage.Setting)
        {
            item.ContextMenuStrip = new ContextMenuStrip();
            ((MyListItem)item).AddCtr(this);
            this.MouseDown += (sender, e) =>
            {
                ContextMenuStrip menu = item.ContextMenuStrip;
                if(menu == null || menu.IsDisposed) return;
                if(menu.Visible) menu.Close();
                else menu.Show(this, 0, Height);
            };
        }
    }
}