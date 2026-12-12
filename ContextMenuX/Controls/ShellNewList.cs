using ContextMenuX.Controls;
using ContextMenuX.Methods;
using ContextMenuX.Controls.Interfaces;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Windows.Forms;

namespace ContextMenuX.Controls
{
    sealed class ShellNewList : MyList
    {
        public const string ShellNewPath = @"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Discardable\PostSetup\ShellNew";

        public ShellNewSeparator Separator;
        private bool creatingItem;

        internal IEnumerable<object> LoadSteps()
        {
            this.AddNewItem();
            var lockItem = new ShellNewLockItem(this);
            this.AddItem(lockItem);
            Separator = new ShellNewSeparator();
            this.AddItem(Separator);
            List<string> extensions;
            bool isLocked = lockItem.ChkVisible.Checked;
            if(isLocked && Registry.GetValue(ShellNewPath, "Classes", null) is string[] cached)
                extensions = cached.ToList();
            else
            {
                extensions = new List<string> { "Folder" };
                using var classes = RegistryKey.OpenBaseKey(RegistryHive.ClassesRoot, RegistryView.Default);
                extensions.AddRange(Array.FindAll(classes.GetSubKeyNames(), name => name.StartsWith(".")));
                if(WinOsVersion.Current < WinOsVersion.Win10) extensions.Add("Briefcase");
            }

            foreach(string extension in ShellNewItem.UnableSortExtensions)
            {
                int index = extensions.FindIndex(name => string.Equals(name, extension, StringComparison.OrdinalIgnoreCase));
                if(index >= 0)
                {
                    extensions.RemoveAt(index);
                    extensions.Insert(0, extension);
                }
            }
            using(RegistryKey root = RegistryKey.OpenBaseKey(RegistryHive.ClassesRoot, RegistryView.Default))
            {
                foreach(string extension in extensions)
                {
                    yield return null;
                    using(RegistryKey extKey = root.OpenSubKey(extension))
                    {
                        string defaultOpenMode = extKey?.GetValue("")?.ToString();
                        if(string.IsNullOrEmpty(defaultOpenMode) || defaultOpenMode.Length > 255 || extKey.SubKeyCount == 0) continue;
                        using(RegistryKey tKey = extKey.OpenSubKey(defaultOpenMode))
                        {
                            foreach(string part in ShellNewItem.SnParts)
                            {
                                using(RegistryKey snKey = (tKey ?? extKey).OpenSubKey(part))
                                {
                                    if(snKey != null && snKey.GetValueNames().Any(name =>
                                        ShellNewItem.EffectValueNames.Contains(name, StringComparer.OrdinalIgnoreCase)))
                                    {
                                        using var mode = root.OpenSubKey(defaultOpenMode);
                                        if(mode == null) break;
                                        string friendly = ResourceString.GetDirectString(mode.GetValue("FriendlyTypeName")?.ToString());
                                        string fallback = friendly.IsNullOrWhiteSpace() ? mode.GetValue("")?.ToString() : null;
                                        if(friendly.IsNullOrWhiteSpace() && fallback.IsNullOrWhiteSpace()) break;
                                        string text = ShellNewItem.ResolveMenuText(snKey.GetValue("MenuText")?.ToString())
                                            ?? (string.IsNullOrEmpty(friendly) ? fallback : friendly);
                                        ShellNewItem item = new ShellNewItem(this, snKey.Name, isLocked, text);
                                        if(item.BeforeSeparator)
                                        {
                                            int index2 = this.GetItemIndex(Separator);
                                            this.InsertItem(item, index2);
                                        }
                                        else
                                        {
                                            this.AddItem(item);
                                        }
                                        break;
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }

        public void MoveItem(ShellNewItem shellNewItem, bool isUp)
        {
            int index = this.GetItemIndex(shellNewItem);
            index += isUp ? -1 : 1;
            if(index < 0 || index >= this.Controls.Count) return;
            Control ctr = this.Controls[index];
            if(ctr is ShellNewItem item && item.CanSort)
            {
                string[] order = GetSortOrder();
                int source = Array.IndexOf(order, shellNewItem.Extension);
                int destination = Array.IndexOf(order, item.Extension);
                if(source < 0 || destination < 0) return;
                (order[source], order[destination]) = (order[destination], order[source]);
                try
                {
                    ShellNewSorting.Save(ShellNewPath, order, false, WriteSortOrder);
                    this.SetItemIndex(shellNewItem, index);
                }
                catch(Exception exception)
                {
                    AppMessageBox.Show("保存新建菜单顺序未完成，请刷新核对。\r\n" + exception.Message);
                }
            }
        }

        private string[] GetSortOrder()
        {
            List<string> extensions = new List<string>();
            for(int i = 2; i < this.Controls.Count; i++)
            {
                if(Controls[i] is ShellNewItem item)
                {
                    extensions.Add(item.Extension);
                }
            }
            return extensions.ToArray();
        }

        private static void WriteSortOrder(string[] extensions) =>
            RegistryEx.SetValue(ShellNewPath, "Classes", extensions, RegistryValueKind.MultiString);

        public void SaveSorting() => SaveSorting(false);

        private void SaveSorting(bool enableLock) =>
            ShellNewSorting.Save(ShellNewPath, GetSortOrder(), enableLock, WriteSortOrder);

        private void AddNewItem()
        {
            NewItem newItem = new NewItem();
            this.AddItem(newItem);
            newItem.AddNewItem += async () =>
            {
                if(creatingItem) return;
                using(FileExtensionDialog dlg = new FileExtensionDialog())
                {
                    if(dlg.ShowDialog() != DialogResult.OK) return;
                    string extension = dlg.Extension;
                    if(extension == ".") return;
                    string openMode = FileExtension.GetOpenMode(extension);
                    if(string.IsNullOrEmpty(openMode))
                    {
                        if(AppMessageBox.Show(AppString.Message.NoOpenModeExtension,
                            MessageBoxButtons.OKCancel) == DialogResult.OK)
                        {
                            ExternalProgram.ShowOpenWithDialog(extension);
                        }
                        return;
                    }
                    foreach(Control ctr in this.Controls)
                    {
                        if(ctr is ShellNewItem item)
                        {
                            if(item.Extension.Equals(extension, StringComparison.OrdinalIgnoreCase))
                            {
                                AppMessageBox.Show(AppString.Message.HasBeenAdded);
                                return;
                            }
                        }
                    }

                    string extensionPath = $@"{RegistryEx.CLASSES_ROOT}\{extension}";
                    try
                    {
                        creatingItem = true;
                        bool useGithub = AppConfig.RequestUseGithub;
                        byte[] bytes = null;
                        string templateInfo;
                        try
                        {
                            bytes = await ShellNewTemplates.DownloadAsync(extension, useGithub);
                            templateInfo = bytes == null
                                ? "在线目录没有此扩展名的模板。本次将创建空文件项。"
                                : $"本次将使用在线模板（{bytes.Length} 字节）。";
                        }
                        catch(Exception exception) when(exception is HttpRequestException || exception is IOException ||
                            exception is InvalidDataException || exception is JsonException || exception is OperationCanceledException)
                        {
                            templateInfo = "未能读取在线模板。继续将创建空文件项。若需使用模板，请取消后重试。\r\n" +
                                exception.Message;
                        }
                        if(IsDisposed || newItem.IsDisposed || newItem.Parent != this) return;
                        if(AppMessageBox.Show(templateInfo + "\r\n\r\n新建项将写入当前用户 Classes，并保存创建记录。\r\n"
                            + "若扩展名缺少默认关联，会另存单值记录后补写；两项需分别恢复。\r\n是否继续？",
                            MessageBoxButtons.OKCancel) != DialogResult.OK) return;
                        RegistryEx.CreateShellNew(extensionPath, openMode, bytes);
                        ShellNewItem item = new ShellNewItem(this, extensionPath + @"\ShellNew");
                        this.AddItem(item);
                        item.Focus();
                        if(item.ItemText.IsNullOrWhiteSpace())
                        {
                            item.ItemText = FileExtension.GetExtentionInfo(FileExtension.AssocStr.FriendlyDocName, extension);
                        }
                        if(ShellNewLockItem.IsLocked) this.SaveSorting();
                    }
                    catch(Exception error)
                    {
                        if(!IsDisposed) AppMessageBox.Show("新建菜单未全部完成。请刷新核对，并查看操作历史。\r\n" + error.Message);
                    }
                    finally { creatingItem = false; }
                }
            };
        }

        public sealed class ShellNewLockItem : MyListItem, IChkVisibleItem, IBtnShowMenuItem, ITsiWebSearchItem, ITsiRegPathItem
        {
            public ShellNewLockItem(ShellNewList list)
            {
                this.Owner = list;
                this.Image = AppImage.Lock;
                ShellNewSortState state = ShellNewSorting.ReadState(ShellNewPath);
                bool externalLock = state == ShellNewSortState.Unavailable;
                this.Text = externalLock ? AppString.Other.LockNewMenu + "（保留现有权限）" : AppString.Other.LockNewMenu;
                BtnShowMenu = new MenuButton(this);
                ChkVisible = new VisibleCheckBox(this) { Checked = state == ShellNewSortState.ManagedLock, Enabled = !externalLock };
                ToolTipBox.SetToolTip(ChkVisible, externalLock
                    ? "此项由旧版本或其他程序设置权限，或者无法读取权限。请打开对应注册表项核对。"
                    : AppString.Tip.LockNewMenu);
                TsiSearch = new WebSearchMenuItem(this);
                TsiRegLocation = new RegLocationMenuItem(this);
                this.ContextMenuStrip.Items.AddRange(new ToolStripItem[]
                    { TsiSearch, new ToolStripSeparator(), TsiRegLocation });
            }

            public MenuButton BtnShowMenu { get; set; }
            public WebSearchMenuItem TsiSearch { get; set; }
            public RegLocationMenuItem TsiRegLocation { get; set; }
            public VisibleCheckBox ChkVisible { get; set; }
            public ShellNewList Owner { get; private set; }

            public bool ItemVisible
            {
                get => IsLocked;
                set
                {
                    if(value) Owner.SaveSorting(true);
                    else ShellNewSorting.Unlock(ShellNewPath);
                    foreach(Control ctr in Owner.Controls)
                    {
                        if(ctr is ShellNewItem item)
                        {
                            item.SetSortabled(value);
                        }
                    }
                }
            }

            public string SearchText => Text;
            public string RegPath => ShellNewPath;
            public string ValueName => "Classes";

            public static bool IsLocked => ShellNewSorting.ReadState(ShellNewPath) == ShellNewSortState.ManagedLock;
        }

        public sealed class ShellNewSeparator : MyListItem
        {
            public ShellNewSeparator()
            {
                this.Text = AppString.Other.Separator;
                this.HasImage = false;
            }
        }
    }
}
