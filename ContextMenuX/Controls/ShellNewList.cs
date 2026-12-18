using ContextMenuX.Controls;
using ContextMenuX.Methods;
using ContextMenuX.Controls.Interfaces;
using Microsoft.Win32;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ContextMenuX.Controls
{
    sealed class ShellNewList : MyList
    {
        public const string ShellNewPath = @"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Discardable\PostSetup\ShellNew";

        public ShellNewSeparator Separator;
        private bool creatingItem;
        private string[] loadedOrder;

        internal IEnumerable<object> LoadSteps()
        {
            var lockItem = new ShellNewLockItem(this);
            this.AddItem(lockItem);
            bool isLocked = lockItem.ChkVisible.Checked;
            loadedOrder = lockItem.CanReadOrder
                ? Registry.GetValue(ShellNewPath, "Classes", null) as string[] : null;
            string[] cached = isLocked ? loadedOrder : null;
            var matches = new ConcurrentQueue<NewMenuEntry>();
            using var cancellation = new CancellationTokenSource();
            CancellationToken token = cancellation.Token;
            var scan = Task.Run(() => ScanExtensions(cached, matches, token), token);
            try
            {
                this.AddNewItem();
                Separator = new ShellNewSeparator();
                this.AddItem(Separator);
                // The worker owns all scan handles. Only immutable values cross to the UI.
                while(!scan.IsCompleted || !matches.IsEmpty)
                {
                    if(!matches.TryDequeue(out var entry))
                    {
                        yield return scan;
                        continue;
                    }
                    string text = ShellNewItem.DisplayName(entry.MenuText, entry.FriendlyName, entry.Fallback, entry.Extension);
                    var item = new ShellNewItem(this, entry.Path, isLocked, text);
                    item.SetHint(entry.Conflict, string.IsNullOrWhiteSpace(entry.Fallback));
                    if(item.BeforeSeparator) InsertItem(item, GetItemIndex(Separator));
                    else AddItem(item);
                    yield return null;
                }
                scan.GetAwaiter().GetResult();
            }
            finally
            {
                cancellation.Cancel();
                // A cancelled page no longer has a consumer to observe a late scan error.
                if(!scan.IsCompletedSuccessfully)
                    _ = scan.ContinueWith(task => System.Diagnostics.Trace.WriteLine(task.Exception),
                        CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
            }
        }

        private sealed record NewMenuEntry(string Path, string Extension, string FriendlyName, string Fallback, string MenuText,
            bool Conflict);

        private static IEnumerable<string> GetExtensions(string[] cached, Func<string[]> enumerate)
        {
            if(cached != null)
            {
                // Preserve the saved order and membership, including an empty locked list.
                var ordered = cached.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                foreach(string fixedName in ShellNewItem.UnableSortExtensions)
                {
                    int index = ordered.FindIndex(name => string.Equals(name, fixedName, StringComparison.OrdinalIgnoreCase));
                    if(index < 0) continue;
                    ordered.RemoveAt(index);
                    ordered.Insert(0, fixedName);
                }
                foreach(string name in ordered) yield return name;
                yield break;
            }

            // Probe the fixed entries first so their rows can paint during HKCR enumeration.
            foreach(string name in ShellNewItem.UnableSortExtensions.Reverse()) yield return name;
            foreach(string name in enumerate())
                if(name.StartsWith(".", StringComparison.Ordinal)
                    && !ShellNewItem.UnableSortExtensions.Contains(name, StringComparer.OrdinalIgnoreCase))
                    yield return name;
            if(WinOsVersion.Current < WinOsVersion.Win10) yield return "Briefcase";
        }

        private static void ScanExtensions(string[] cached, ConcurrentQueue<NewMenuEntry> matches, CancellationToken token)
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.ClassesRoot, RegistryView.Default);
            foreach(string extension in GetExtensions(cached, root.GetSubKeyNames))
            {
                if(token.IsCancellationRequested) return;
                using var extKey = root.OpenSubKey(extension);
                string defaultOpenMode = extKey?.GetValue("")?.ToString();
                if(string.IsNullOrEmpty(defaultOpenMode) || defaultOpenMode.Length > 255 || extKey.SubKeyCount == 0) continue;
                using var typeKey = extKey.OpenSubKey(defaultOpenMode);
                var parent = typeKey ?? extKey;
                bool? conflict = null;
                foreach(string part in ShellNewItem.SnParts)
                {
                    using var key = parent.OpenSubKey(part);
                    if(key == null || !key.GetValueNames().Any(name =>
                        ShellNewItem.EffectValueNames.Contains(name, StringComparer.OrdinalIgnoreCase))) continue;
                    conflict ??= parent.SubKeyCount >= 2
                        && parent.GetSubKeyNames().Intersect(ShellNewItem.SnParts, StringComparer.OrdinalIgnoreCase).Count() == 2;
                    using var mode = root.OpenSubKey(defaultOpenMode);
                    if(mode != null)
                        matches.Enqueue(new NewMenuEntry(key.Name, extension, mode.GetValue("FriendlyTypeName")?.ToString(),
                            mode.GetValue("")?.ToString(), key.GetValue("MenuText")?.ToString(), conflict.Value));
                }
            }
        }

        public void MoveItem(ShellNewItem shellNewItem, bool isUp)
        {
            try
            {
                var rows = Controls.Cast<Control>().ToArray();
                var names = rows.Select(row => row is ShellNewItem { CanSort: true } item ? item.Extension : null).ToArray();
                int[] positions = ShellNewSorting.ReorderRows(names, GetItemIndex(shellNewItem), isUp);
                if(positions == null) return;
                var reordered = positions.Select(i => rows[i]).ToArray();
                SaveOrder(ShellNewSorting.MergeOrder(loadedOrder, GetSortOrder(reordered)), false);
                SuspendLayout();
                try
                {
                    for(int i = 0; i < reordered.Length; i++)
                        if(Controls[i] != reordered[i]) Controls.SetChildIndex(reordered[i], i);
                }
                finally { ResumeLayout(); }
            }
            catch(Exception exception)
            {
                AppMessageBox.Show("保存新建菜单顺序未完成，请刷新核对。\r\n" + exception.Message);
            }
        }

        private static string[] GetSortOrder(IEnumerable<Control> rows) => rows.OfType<ShellNewItem>()
            .Select(item => item.Extension).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        private void SaveOrder(string[] order, bool enableLock)
        {
            ShellNewSorting.Save(ShellNewPath, order, enableLock, values =>
            {
                RegistryEx.SetShellNewOrder(ShellNewPath, loadedOrder, values);
                loadedOrder = values;
            });
        }

        public void SaveSorting() => SaveSorting(false);

        private void SaveSorting(bool enableLock) =>
            SaveOrder(ShellNewSorting.MergeOrder(loadedOrder, GetSortOrder(Controls.Cast<Control>())), enableLock);

        internal void RemoveFromSorting(string extension)
        {
            if(loadedOrder == null || !loadedOrder.Contains(extension, StringComparer.OrdinalIgnoreCase)) return;
            SaveOrder(loadedOrder.Where(name => !name.Equals(extension, StringComparison.OrdinalIgnoreCase)).ToArray(), false);
        }

        private void AddNewItem()
        {
            NewItem newItem = new NewItem();
            this.InsertItem(newItem, 0);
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
                            await ExternalProgram.ShowOpenWithDialog(extension);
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
                        newItem.Enabled = false;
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
                        if(IsDisposed || newItem.IsDisposed || newItem.Parent != this) return;
                        if(!string.Equals(openMode, FileExtension.GetOpenMode(extension), StringComparison.OrdinalIgnoreCase))
                            throw new IOException("下载期间文件关联已变化，请刷新后重试。");
                        RegistryEx.CreateShellNew(extensionPath, openMode, bytes);
                        ShellNewItem item = new ShellNewItem(this, extensionPath + @"\ShellNew");
                        this.AddItem(item);
                        item.Focus();
                        if(string.Equals(item.Text, extension, StringComparison.OrdinalIgnoreCase))
                            AppMessageBox.Show("已创建新建项。文件类型缺少显示名称时，资源管理器可能不显示此项。"
                                + "\r\n工具暂以扩展名显示，未改写共享的文件类型名称。");
                        if(ShellNewLockItem.IsLocked)
                        {
                            try { SaveSorting(); }
                            catch(Exception error)
                            {
                                AppMessageBox.Show("新建项已创建，但排序未能确认。请刷新核对排序缓存与操作历史。\r\n" + error.Message);
                            }
                        }
                    }
                    catch(Exception error)
                    {
                        if(!IsDisposed) AppMessageBox.Show("新建菜单未全部完成。请刷新核对，并查看操作历史。\r\n" + error.Message);
                    }
                    finally
                    {
                        creatingItem = false;
                        if(!newItem.IsDisposed && newItem.Parent == this) newItem.Enabled = true;
                    }
                }
            };
        }

        public sealed class ShellNewLockItem : MyListItem, IChkVisibleItem, IBtnShowMenuItem, ITsiWebSearchItem, ITsiRegPathItem
        {
            internal bool CanReadOrder { get; }

            public ShellNewLockItem(ShellNewList list)
            {
                this.Owner = list;
                this.Image = AppImage.Lock;
                ShellNewSortState state = ShellNewSorting.ReadState(ShellNewPath);
                bool externalLock = state == ShellNewSortState.Unavailable;
                CanReadOrder = !externalLock;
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
