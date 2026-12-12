using ContextMenuX.Controls;
using ContextMenuX.Methods;
using ContextMenuX.Controls.Interfaces;
using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using static ContextMenuX.Methods.ObjectPath;

namespace ContextMenuX.Controls
{
    class FoldSubItem : MyListItem
    {
        public FoldGroupItem FoldGroupItem { get; set; }

        public void Indent()
        {
            int w = 40.DpiZoom();
            this.Controls["Image"].Left += w;
            this.Controls["Text"].Left += w;
        }
    }

    class FoldGroupItem : MyListItem, IBtnShowMenuItem
    {
        private bool isFold;
        public bool IsFold
        {
            get => isFold;
            set
            {
                if(isFold == value) return;
                isFold = value;
                FoldMe(value);
            }
        }

        public string GroupPath { get; set; }
        public PathType PathType { get; set; }

        public MenuButton BtnShowMenu { get; set; }
        readonly PictureButton btnFold;
        readonly PictureButton btnOpenPath;
        readonly ToolStripMenuItem tsiFoldAll = new ToolStripMenuItem(AppString.Menu.FoldAll);
        readonly ToolStripMenuItem tsiUnfoldAll = new ToolStripMenuItem(AppString.Menu.UnfoldAll);

        public FoldGroupItem(string groupPath, PathType pathType)
        {
            btnFold = new PictureButton(AppImage.Up);
            BtnShowMenu = new MenuButton(this);
            btnOpenPath = new PictureButton(AppImage.Open);

            if(pathType == PathType.File || pathType == PathType.Directory)
            {
                groupPath = Environment.ExpandEnvironmentVariables(groupPath);
            }
            string tip = null;
            Action openPath = null;
            switch(pathType)
            {
                case PathType.File:
                    tip = AppString.Menu.FileLocation;
                    this.Text = Path.GetFileNameWithoutExtension(groupPath);
                    this.SetOwnedIcon(ResourceIcon.GetExtensionIcon(groupPath), AppImage.File);
                    openPath = () => ExternalProgram.JumpExplorer(groupPath, AppConfig.OpenMoreExplorer);
                    break;
                case PathType.Directory:
                    tip = AppString.Menu.FileLocation;
                    this.Text = Path.GetFileNameWithoutExtension(groupPath);
                    this.SetOwnedIcon(ResourceIcon.GetFolderIcon(groupPath), AppImage.Folder);
                    openPath = () => ExternalProgram.OpenDirectory(this.GroupPath);
                    break;
                case PathType.Registry:
                    tip = AppString.Menu.RegistryLocation;
                    openPath = () => ExternalProgram.JumpRegEdit(groupPath, null, AppConfig.OpenMoreRegedit);
                    break;
            }
            this.PathType = pathType;
            this.GroupPath = groupPath;
            var groupFont = new Font(this.Font, FontStyle.Bold);
            this.Font = groupFont;
            Disposed += (_, _) => groupFont.Dispose();
            this.AddCtrs(new[] { btnFold, btnOpenPath });
            this.ContextMenuStrip.Items.AddRange(new[] { tsiFoldAll, tsiUnfoldAll });
            this.MouseDown += (sender, e) =>
            {
                if(e.Button == MouseButtons.Left) Fold();
            };
            btnFold.MouseDown += (sender, e) =>
            {
                Fold();
                btnFold.Image = btnFold.BaseImage;
            };
            tsiFoldAll.Click += (sender, e) => FoldAll(true);
            tsiUnfoldAll.Click += (sender, e) => FoldAll(false);
            btnOpenPath.MouseDown += (sender, e) => openPath.Invoke();
            ToolTipBox.SetToolTip(btnOpenPath, tip);
        }

        public void SetVisibleWithSubItemCount()
        {
            foreach(Control ctr in this.Parent.Controls)
            {
                if(ctr is FoldSubItem item && item.FoldGroupItem == this)
                {
                    this.Visible = true;
                    return;
                }
            }
            this.Visible = false;
        }

        private void Fold()
        {
            this.Parent.SuspendLayout();
            this.IsFold = !this.IsFold;
            this.Parent.ResumeLayout();
        }

        private void FoldMe(bool isFold)
        {
            btnFold.BaseImage = isFold ? AppImage.Down : AppImage.Up;
            foreach(Control ctr in this.Parent?.Controls)
            {
                if(ctr is FoldSubItem item && item.FoldGroupItem == this) ctr.Visible = !isFold;
            }
        }

        private void FoldAll(bool isFold)
        {
            this.Parent.SuspendLayout();
            foreach(Control ctr in this.Parent.Controls)
            {
                if(ctr is FoldGroupItem groupItem) groupItem.IsFold = isFold;
            }
            this.Parent.ResumeLayout();
        }
    }
}
