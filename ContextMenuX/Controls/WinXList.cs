using ContextMenuX.Controls;
using ContextMenuX.Methods;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace ContextMenuX.Controls
{
    sealed class WinXList : MyList
    {
        public static readonly string WinXPath = Environment.ExpandEnvironmentVariables(@"%LocalAppData%\Microsoft\Windows\WinX");
        public static readonly string DefaultWinXPath = Environment.ExpandEnvironmentVariables(@"%SystemDrive%\Users\Default\AppData\Local\Microsoft\Windows\WinX");

        public void LoadItems()
        {
            if(WinOsVersion.Current >= WinOsVersion.Win8)
            {
                this.AddNewItem();
                this.LoadWinXItems();
            }
        }

        private void LoadWinXItems()
        {
            if(!Directory.Exists(WinXPath)) return;
            string[] dirPaths = Directory.GetDirectories(WinXPath);
            Array.Reverse(dirPaths);
            foreach(string dirPath in dirPaths)
            {
                WinXGroupItem groupItem = new WinXGroupItem(dirPath);
                this.AddItem(groupItem);
                string[] lnkPaths = GetDisplayPaths(dirPath);
                bool canSort = AppConfig.WinXSortable && CanSortPaths(lnkPaths);
                foreach(string path in lnkPaths)
                {
                    WinXItem winXItem = new WinXItem(path, groupItem);
                    winXItem.BtnMoveDown.Visible = winXItem.BtnMoveUp.Visible = canSort;
                    this.AddItem(winXItem);
                }
            }
        }

        private void AddNewItem()
        {
            NewItem newItem = new NewItem();
            this.AddItem(newItem);
            PictureButton btnCreateDir = new PictureButton(AppImage.NewFolder);
            ToolTipBox.SetToolTip(btnCreateDir, AppString.Tip.CreateGroup);
            newItem.AddCtr(btnCreateDir);
            btnCreateDir.MouseDown += (sender, e) => CreateNewGroup();
            newItem.AddNewItem += () =>
            {
                using(NewLnkFileDialog dlg1 = new NewLnkFileDialog())
                {
                    if(dlg1.ShowDialog() != DialogResult.OK) return;
                    using(SelectDialog dlg2 = new SelectDialog())
                    {
                        dlg2.Title = AppString.Dialog.SelectGroup;
                        dlg2.Items = GetGroupNames();
                        if(dlg2.ShowDialog() != DialogResult.OK) return;
                        string dirName = dlg2.Selected;
                        string dirPath = $@"{WinXPath}\{dirName}";
                        string itemText = dlg1.ItemText;
                        string targetPath = dlg1.ItemFilePath;
                        string arguments = dlg1.Arguments;
                        string workDir = Path.GetDirectoryName(targetPath);
                        string extension = Path.GetExtension(targetPath).ToLower();
                        string fileName = Path.GetFileNameWithoutExtension(targetPath);
                        int count = Directory.GetFiles(dirPath, "*.lnk").Length;
                        string index = (count + 1).ToString().PadLeft(2, '0');
                        string lnkName = $"{index} - {fileName}.lnk";
                        string lnkPath = $@"{dirPath}\{lnkName}";
                        lnkPath = ObjectPath.GetNewPathWithIndex(lnkPath, ObjectPath.PathType.File);
                        try
                        {
                            DesktopIni.ValidateLocalizedFileName(lnkPath, itemText);
                            GuardedFiles.Run("WinX.Create", new[] { lnkPath, DesktopIni.GetDesktopIniPath(lnkPath) }, () =>
                            {
                                using(ShellLink shellLink = new ShellLink(lnkPath))
                                {
                                    if(extension == ".lnk")
                                    {
                                        File.Copy(targetPath, lnkPath);
                                        File.SetAttributes(lnkPath, File.GetAttributes(lnkPath) & ~FileAttributes.ReadOnly);
                                        shellLink.Load();
                                    }
                                    else
                                    {
                                        shellLink.TargetPath = targetPath;
                                        shellLink.Arguments = arguments;
                                        shellLink.WorkingDirectory = workDir;
                                    }
                                    shellLink.Description = itemText;
                                    shellLink.Save();
                                }
                                DesktopIni.SetLocalizedFileNames(lnkPath, itemText);
                                WinXHasher.HashLnk(lnkPath);
                            });
                        }
                        catch(Exception error) { AppMessageBox.Show(error.Message); return; }
                        foreach(MyListItem ctr in this.Controls)
                        {
                            if(ctr is WinXGroupItem groupItem && groupItem.Text == dirName)
                            {
                                WinXItem item = new WinXItem(lnkPath, groupItem) { Visible = !groupItem.IsFold };
                                item.BtnMoveDown.Visible = item.BtnMoveUp.Visible = AppConfig.WinXSortable
                                    && CanSortPaths(Directory.GetFiles(dirPath, "*.lnk"));
                                this.InsertItem(item, this.GetItemIndex(groupItem) + 1);
                                break;
                            }
                        }
                        ExplorerRestarter.Show();
                    }
                }
            };
        }

        private void CreateNewGroup()
        {
            string dirPath = ObjectPath.GetNewPathWithIndex($@"{WinXPath}\Group", ObjectPath.PathType.Directory, 1);
            try { GuardedFiles.History.CreateWinXGroup(WinXPath, dirPath); }
            catch(Exception error) { AppMessageBox.Show(error.Message); return; }
            this.InsertItem(new WinXGroupItem(dirPath), 1);
        }

        public static string[] GetGroupNames()
        {
            List<string> items = new List<string>();
            DirectoryInfo winxDi = new DirectoryInfo(WinXPath);
            foreach(DirectoryInfo di in winxDi.GetDirectories()) items.Add(di.Name);
            items.Reverse();
            return items.ToArray();
        }

        // Enumeration never normalizes names, edits desktop.ini or saves shortcuts.
        private static string[] GetDisplayPaths(string groupPath)
        {
            string[] paths = Directory.GetFiles(groupPath, "*.lnk");
            Array.Reverse(paths);
            return paths;
        }

        internal static bool CanSortPaths(string[] paths)
        {
            string[] names = paths.Select(Path.GetFileNameWithoutExtension).ToArray();
            return names.All(name => name.Length > 5 && name[0] >= '0' && name[0] <= '9'
                && name[1] >= '0' && name[1] <= '9' && name.Substring(2, 3) == " - ")
                && names.Select(name => name.Substring(0, 2)).Distinct().Count() == names.Length;
        }
    }
}
