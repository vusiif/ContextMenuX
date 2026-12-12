using ContextMenuX.Controls;
using ContextMenuX.Methods;
using System;
using System.ComponentModel;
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
        private sealed class DeferredMenu : ContextMenuStrip
        {
            private Action initialize;

            public DeferredMenu(Action initialize) => this.initialize = initialize;

            protected override void OnOpening(CancelEventArgs e)
            {
                if(initialize != null)
                {
                    // Populate before dispatching Opening so state checks run even on first use.
                    initialize();
                    initialize = null;
                    e.Cancel = Items.Count == 0;
                }
                base.OnOpening(e);
            }
        }

        public MenuButton(IBtnShowMenuItem item, Action initializeMenu = null) : base(AppImage.Setting)
        {
            var row = (MyListItem)item;
            var ownedMenu = initializeMenu == null ? new ContextMenuStrip() : new DeferredMenu(initializeMenu);
            item.ContextMenuStrip = ownedMenu;
            row.Disposed += (_, _) => ownedMenu.Dispose();
            row.AddCtr(this);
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
