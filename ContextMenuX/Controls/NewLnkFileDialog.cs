using ContextMenuX.Methods;
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ContextMenuX.Controls
{
    sealed class NewLnkFileDialog : CommonDialog
    {
        public string ItemText { get; set; }
        public string ItemFilePath { get; set; }
        public string Arguments { get; set; }
        public string FileFilter { get; set; }
        public override void Reset() { }

        protected override bool RunDialog(IntPtr hwndOwner)
        {
            using(NewLnkForm frm = new NewLnkForm())
            {
                frm.FileFilter = this.FileFilter;
                frm.TopMost = AppConfig.TopMost;
                bool flag = frm.ShowDialog() == DialogResult.OK;
                if(flag)
                {
                    this.ItemText = frm.ItemText;
                    this.ItemFilePath = frm.ItemFilePath;
                    this.Arguments = frm.Arguments;
                }
                return flag;
            }
        }

        sealed class NewLnkForm : NewItemForm
        {
            public string FileFilter { get; set; }

            readonly RadioButton rdoFile = new RadioButton
            {
                Text = AppString.SideBar.File,
                AutoSize = true,
                Checked = true
            };
            readonly RadioButton rdoFolder = new RadioButton
            {
                Text = AppString.SideBar.Folder,
                AutoSize = true
            };

            protected override void InitializeComponents()
            {
                base.InitializeComponents();
                this.Controls.AddRange(new Control[] { rdoFile, rdoFolder });
                rdoFile.Top = rdoFolder.Top = btnOK.Top + (btnOK.Height - rdoFile.Height) / 2;
                rdoFile.Left = lblCommand.Left;
                rdoFolder.Left = rdoFile.Right + 20.DpiZoom();

                btnBrowse.Click += (sender, e) =>
                {
                    if(rdoFile.Checked) BrowseFile();
                    else BrowseFolder();
                };

                btnOK.Click += (sender, e) =>
                {
                    if(ItemText.IsNullOrWhiteSpace())
                    {
                        AppMessageBox.Show(AppString.Message.TextCannotBeEmpty);
                    }
                    else if(ItemFilePath.IsNullOrWhiteSpace())
                    {
                        AppMessageBox.Show(AppString.Message.CommandCannotBeEmpty);
                    }
                    else if(rdoFile.Checked)
                    {
                        if(!ObjectPath.GetFullFilePath(ItemFilePath, out string path))
                        {
                            AppMessageBox.Show(AppString.Message.FileNotExists);
                            return;
                        }
                        if(IsShortcut(path))
                        {
                            if(!TryReadShortcut(path, false, out string target, out _)) return;
                            ItemFilePath = target;
                        }
                        DialogResult = DialogResult.OK;
                    }
                    else if(!Directory.Exists(ItemFilePath)) AppMessageBox.Show(AppString.Message.FolderNotExists);
                    else DialogResult = DialogResult.OK;
                };
            }

            private static bool IsShortcut(string path) =>
                string.Equals(Path.GetExtension(path), ".lnk", StringComparison.OrdinalIgnoreCase);

            private static bool TryReadShortcut(string path, bool importArguments, out string target, out string arguments)
            {
                target = path;
                arguments = null;
                try
                {
                    if(!File.Exists(path)) throw new FileNotFoundException(AppString.Message.FileNotExists, path);
                    using var shortcut = new ShellLink(path);
                    string candidate = shortcut.TargetPath;
                    // Keep a shell namespace link if it has no ordinary filesystem target.
                    if(File.Exists(candidate))
                    {
                        if(importArguments) arguments = shortcut.Arguments;
                        target = candidate;
                    }
                    return true;
                }
                catch(Exception error) when(error is IOException or UnauthorizedAccessException or ExternalException)
                {
                    AppMessageBox.Show("无法读取快捷方式。\r\n" + error.Message);
                    return false;
                }
            }

            private void BrowseFile()
            {
                using(OpenFileDialog dlg = new OpenFileDialog())
                {
                    dlg.Filter = this.FileFilter;
                    //取消获取lnk目标路径，可选中UWP快捷方式
                    dlg.DereferenceLinks = false;
                    if(dlg.ShowDialog() != DialogResult.OK) return;
                    string target = dlg.FileName;
                    string arguments = null;
                    if(IsShortcut(dlg.FileName) && !TryReadShortcut(dlg.FileName, true, out target, out arguments)) return;
                    ItemFilePath = target;
                    if(arguments != null) Arguments = arguments;
                    ItemText = Path.GetFileNameWithoutExtension(dlg.FileName);
                }
            }

            private void BrowseFolder()
            {
                using(FolderBrowserDialog dlg = new FolderBrowserDialog())
                {
                    if(Directory.Exists(ItemFilePath)) dlg.SelectedPath = ItemFilePath;
                    else dlg.SelectedPath = Application.StartupPath;
                    if(dlg.ShowDialog() == DialogResult.OK)
                    {
                        ItemFilePath = dlg.SelectedPath;
                        ItemText = Path.GetFileNameWithoutExtension(dlg.SelectedPath);
                    }
                }
            }
        }
    }
}
