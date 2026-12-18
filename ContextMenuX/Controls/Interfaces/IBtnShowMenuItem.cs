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
        internal string LoadedStamp { get; set; }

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
            if(item is ITsiRegDeleteItem registration)
            {
                row.ParentChanged += (_, _) =>
                {
                    if(row.Parent == null || LoadedStamp != null || row.IsDisposed) return;
                    try { LoadedStamp = RegistryEx.RegistrationStamp(registration.RegPath); }
                    catch(Exception error)
                    {
                        // A row may be readable without enough access to verify a recursive deletion.
                        LoadedStamp = string.Empty;
                        System.Diagnostics.Trace.WriteLine(error.Message);
                    }
                };
            }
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
