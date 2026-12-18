using ContextMenuX.Controls;
using ContextMenuX.Methods;
using ContextMenuX.Controls.Interfaces;
using Microsoft.Win32;
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace ContextMenuX.Controls
{
    /* 新建菜单项成立条件与相关规则:（恶心的关联方式，反复研究了好久）
     * 
     * 1.① 扩展名的关联打开方式（以下简称[OpenMode]，对应路径简称[OpenModePath]）
     *   ② HKCR默认值打开方式（以下简称[DefaultOpenMode]，对应路径简称[DefaultOpenModePath]）
     *   以上两个打开方式不一定相同
     * 
     * 2.① [DefaultOpenMode]不能为空，[DefaultOpenModePath]必须存在
     *   ② 菜单文本也不可为空
     *   ③ ShellNew项中必须存在 NullFile、Data、FileName、Directory、Command 中的一个或多个键值
     *   以上是 Explorer 显示条件。工具仍列出缺少名称的已有注册，便于核对和修复。
     *   
     * 3.菜单名称取值优先级:
     *   ① ShellNew项的 MenuText 键值（必须为带@的资源文件字符串)
     *   ② [DefaultOpenModePath] 的 FriendlyTypeName 键值
     *   ③ [DefaultOpenModePath] 的默认键值
     *   ④ ②和③虽然不是第一优先级，但至少得存在一个，否则菜单不成立
     *   
     * 4.菜单图标取值优先级:
     *   ① ShellNew项的 IconPath 键值
     *   ② [OpenModePath]\DefaultIcon 的默认键值
     *   ③ 关联程序图标
     */

    sealed class ShellNewItem : MyListItem, IChkVisibleItem, ITsiTextItem, IBtnShowMenuItem, IBtnMoveUpDownItem,
         ITsiIconItem, ITsiWebSearchItem, ITsiFilePathItem, ITsiRegPathItem, ITsiRegDeleteItem, ITsiRegExportItem, ITsiCommandItem
    {
        public static readonly string[] SnParts = { "ShellNew", "-ShellNew" };
        public static readonly string[] UnableSortExtensions = { "Folder", ".library-ms" };
        public static readonly string[] DefaultBeforeSeparatorExtensions = { "Folder", ".library-ms", ".lnk" };
        public static readonly string[] EffectValueNames = { "NullFile", "Data", "FileName", "Directory", "Command" };
        private static readonly string[] UnableEditDataValues = { "Directory", "FileName", "Handler", "Command" };
        private static readonly string[] UnableChangeCommandValues = { "Data", "Directory", "FileName", "Handler" };

        public ShellNewItem(ShellNewList list, string regPath)
            : this(list, regPath, ShellNewList.ShellNewLockItem.IsLocked, null) { }

        internal ShellNewItem(ShellNewList list, string regPath, bool isLocked, string itemText)
        {
            this.Owner = list;
            BtnShowMenu = new MenuButton(this, InitializeMenu);
            ChkVisible = new VisibleCheckBox(this);
            BtnMoveDown = new MoveButton(this, false);
            BtnMoveUp = new MoveButton(this, true);
            BtnMoveUp.MouseDown += (sender, e) => Owner.MoveItem(this, true);
            BtnMoveDown.MouseDown += (sender, e) => Owner.MoveItem(this, false);
            SetPath(regPath, itemText);
            SetSortabled(isLocked);
        }

        private string regPath;
        private LinkLabel diagnosticLink;
        public string RegPath
        {
            get => regPath;
            set => SetPath(value, null);
        }

        private void SetPath(string path, string itemText)
        {
            regPath = path;
            this.Text = itemText ?? this.ItemText;
            this.SetOwnedIcon(ItemIcon, AppImage.NotFound);
            if(itemText == null) RefreshHint();
        }

        private void RefreshHint()
        {
            if(Owner == null || IsDisposed) return;
            try
            {
                using var alternate = RegistryEx.GetRegistryKey(BackupPath);
                string mode = DefaultOpenMode;
                SetHint(alternate != null, !string.IsNullOrWhiteSpace(mode) && !mode.Contains('\\')
                    && string.IsNullOrWhiteSpace(RegistryEx.ReadRawText($@"{RegistryEx.CLASSES_ROOT}\{mode}", "")));
            }
            catch(Exception error)
            {
                System.Diagnostics.Trace.WriteLine(error);
            }
        }

        internal void SetHint(bool conflict, bool missingName)
        {
            string hint = conflict ? (ItemVisible ? "启用项 · 冲突" : "禁用项 · 冲突")
                : missingName && ItemVisible && Extension.StartsWith(".") ? "检查类型名称" : null;
            if(hint != null && diagnosticLink == null)
            {
                diagnosticLink = new LinkLabel { AutoSize = true, TabStop = false, LinkColor = Color.DarkGoldenrod };
                diagnosticLink.LinkClicked += (_, _) => ShowDiagnostics();
                AddCtr(diagnosticLink);
            }
            if(diagnosticLink == null) return;
            diagnosticLink.Text = hint ?? "";
            diagnosticLink.Visible = hint != null;
        }

        public string ValueName => null;
        public string SearchText => $"{AppString.SideBar.New} {Text}";
        public string Extension => RegPath.Split('\\')[1];
        private string SnKeyName => RegistryEx.GetKeyName(RegPath);
        private string BackupPath => $@"{RegistryEx.GetParentPath(RegPath)}\{(ItemVisible ? SnParts[1] : SnParts[0])}";
        private string OpenMode => FileExtension.GetOpenMode(Extension);//关联打开方式
        private string OpenModePath => $@"{RegistryEx.CLASSES_ROOT}\{OpenMode}";//关联打开方式注册表路径
        private string DefaultOpenMode => Registry.GetValue($@"{RegistryEx.CLASSES_ROOT}\{Extension}", "", null)?.ToString();//HKCR默认值打开方式
        private string DefaultOpenModePath => $@"{RegistryEx.CLASSES_ROOT}\{DefaultOpenMode}";//HKCR默认值打开方式路径
        public bool CanSort => !UnableSortExtensions.Contains(Extension, StringComparer.OrdinalIgnoreCase);//能够排序的
        private bool CanEditData => TryReadInitialText(RegPath, out _);
        private bool CanChangeCommand
        {
            get
            {
                using var key = RegistryEx.GetRegistryKey(RegPath);
                return key != null && !key.GetValueNames().Any(name => UnableChangeCommandValues.Contains(name, StringComparer.OrdinalIgnoreCase));
            }
        }
        private bool DefaultBeforeSeparator => DefaultBeforeSeparatorExtensions.Contains(Extension, StringComparer.OrdinalIgnoreCase);//默认显示在分割线上不可更改的

        public string ItemFilePath
        {
            get
            {
                string filePath = FileExtension.GetExtentionInfo(FileExtension.AssocStr.Executable, Extension);
                if(File.Exists(filePath)) return filePath;
                using(RegistryKey oKey = RegistryEx.GetRegistryKey(OpenModePath))
                {
                    if(oKey == null) return null;
                    using(RegistryKey aKey = oKey.OpenSubKey("Application"))
                    {
                        string uwp = aKey?.GetValue("AppUserModelID")?.ToString();
                        if(uwp != null) return "shell:AppsFolder\\" + uwp;
                    }
                    using(RegistryKey cKey = oKey.OpenSubKey("CLSID"))
                    {
                        string value = cKey?.GetValue("")?.ToString();
                        if(GuidEx.TryParse(value, out Guid guid))
                        {
                            filePath = GuidInfo.GetFilePath(guid);
                            if(filePath != null) return filePath;
                        }
                    }
                }
                return null;
            }
        }

        public bool ItemVisible
        {
            get => SnKeyName.Equals(SnParts[0], StringComparison.OrdinalIgnoreCase);
            set
            {
                if(value == ItemVisible) return;
                using(var other = RegistryEx.GetRegistryKey(BackupPath))
                {
                    if(other != null)
                    {
                        RefreshHint();
                        throw new IOException($"{Text}（{Extension}）同时存在启用项和禁用项，未覆盖。\r\n"
                            + $"{RegPath}\r\n{BackupPath}\r\n请点击“冲突”对比两项，再决定要保留哪一项。");
                    }
                }
                RegistryEx.MoveTo(RegPath, BackupPath);
                this.RegPath = BackupPath;
            }
        }

        internal static string ResolveMenuText(string value)
        {
            if(value == null || !value.StartsWith("@", StringComparison.Ordinal)) return null;
            string text = ResourceString.GetDirectString(value);
            return string.IsNullOrEmpty(text) ? null : text;
        }

        // A missing display name must never cause an implicit edit to a shared ProgID.
        internal static string DisplayName(string menuText, string friendlyName, string fallback, string extension)
        {
            string name = ResolveMenuText(menuText) ?? ResourceString.GetDirectString(friendlyName);
            if(!string.IsNullOrWhiteSpace(name)) return name;
            return string.IsNullOrWhiteSpace(fallback) ? extension : fallback;
        }

        public string ItemText
        {
            get
            {
                string mode = DefaultOpenMode;
                using var type = string.IsNullOrWhiteSpace(mode) || mode.Contains('\\')
                    ? null : RegistryEx.GetRegistryKey($@"{RegistryEx.CLASSES_ROOT}\{mode}");
                return DisplayName(Registry.GetValue(RegPath, "MenuText", null)?.ToString(),
                    type?.GetValue("FriendlyTypeName")?.ToString(), type?.GetValue("")?.ToString(), Extension);
            }
            set => BeginTextEdit(out _)(value);
        }

        public Action<string> BeginTextEdit(out string initial)
        {
            string mode = DefaultOpenMode;
            if(string.IsNullOrWhiteSpace(mode) || mode.Contains('\\'))
                throw new IOException("缺少有效的默认文件类型关联，未修改菜单名称。");
            var menu = RegistryEx.BeginValueEdit(RegPath, "MenuText");
            var friendly = RegistryEx.BeginValueEdit($@"{RegistryEx.CLASSES_ROOT}\{mode}", "FriendlyTypeName");
            initial = ResolveMenuText(menu.Text) != null ? menu.Text : friendly.Text ?? Text;
            return value =>
            {
                if(!string.Equals(DefaultOpenMode, mode, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("文件类型关联已变化，请刷新后重试。");
                RegistryEx.SaveEdits(friendly.TextChange(DefaultOpenModePath, value), menu.TextChange(RegPath, null));
                Text = ResourceString.GetDirectString(value);
            };
        }

        public string IconLocation
        {
            get
            {
                string value = RegistryEx.ReadRawText(RegPath, "IconPath");
                if(!value.IsNullOrWhiteSpace()) return value;
                value = RegistryEx.ReadRawText($@"{OpenModePath}\DefaultIcon", "");
                if(!value.IsNullOrWhiteSpace()) return value;
                return ItemFilePath;
            }
            set => RegistryEx.SaveEdits(RegistryEx.BeginValueEdit(RegPath, "IconPath").TextChange(RegPath, value));
        }

        public Action<string, int> BeginIconEdit() => ChangeIconMenuItem.EditRegistryIcon(() => RegPath, "IconPath");

        public Icon ItemIcon
        {
            get
            {
                string location = IconLocation;
                if(location == null || location.StartsWith("@"))
                {
                    return ResourceIcon.GetExtensionIcon(Extension);
                } 
                Icon icon = ResourceIcon.GetIcon(location, out string path, out int index);
                if(icon == null) icon = ResourceIcon.GetIcon(path = "imageres.dll", index = -2);
                IconPath = path; IconIndex = index;
                return icon;
            }
        }

        public string IconPath { get; set; }
        public int IconIndex { get; set; }

        internal static bool TryReadInitialText(string path, out string text)
        {
            text = null;
            try
            {
                using var key = RegistryEx.GetRegistryKey(path);
                if(key == null) return false;
                string[] names = key.GetValueNames();
                if(UnableEditDataValues.Any(name => names.Contains(name, StringComparer.OrdinalIgnoreCase))) return false;
                if(!names.Contains("Data", StringComparer.OrdinalIgnoreCase)) return true;
                // A downloaded template can be arbitrary bytes. Never offer a lossy text conversion.
                if(key.GetValueKind("Data") != RegistryValueKind.String) return false;
                text = key.GetValue("Data", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                return text != null;
            }
            catch(Exception error) when(error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                System.Diagnostics.Trace.WriteLine(error);
                return false;
            }
        }

        internal static void SaveInitialText(string path, string original, string text)
        {
            if(!TryReadInitialText(path, out string current) || current != original)
                throw new IOException("新建项的初始数据已变化或无法作为文本编辑，请刷新后重试。");
            if(text != original) RegistryEx.SetShellNewText(path, original, text);
        }

        public string ItemCommand
        {
            get => RegistryEx.ReadRawText(RegPath, "Command");
            set => SaveCommand(value, BeginCommandEdit());
        }

        public RegistryTreeOperations.ValueEdit BeginCommandEdit() => RegistryEx.BeginValueEdit(RegPath, "Command");
        public void SaveCommand(string command, RegistryTreeOperations.ValueEdit edit)
        {
            if(!CanChangeCommand) throw new IOException("新建菜单的命令设置已变化，请刷新后重试。");
            if(command.IsNullOrWhiteSpace())
            {
                if(Registry.GetValue(RegPath, "NullFile", null) == null)
                    throw new IOException(AppString.Message.CommandCannotBeEmpty);
                command = null;
            }
            RegistryEx.SaveEdits(edit.TextChange(RegPath, command));
        }

        public bool BeforeSeparator
        {
            get
            {
                if(DefaultBeforeSeparator) return true;
                else return Registry.GetValue($@"{RegPath}\Config", "BeforeSeparator", null) != null;
            }
            set => SetBeforeSeparator(RegPath, value);
        }

        internal static void SetBeforeSeparator(string regPath, bool value)
        {
            string configPath = $@"{regPath}\Config";
            if(value) RegistryEx.SetValue(configPath, "BeforeSeparator", "");
            else RegistryEx.DeleteValue(configPath, "BeforeSeparator");
            // Keep the key so restoring the recorded value never requires recreating its parent.
        }

        public ShellNewList Owner { get; private set; }
        public MoveButton BtnMoveUp { get; set; }
        public MoveButton BtnMoveDown { get; set; }
        public MenuButton BtnShowMenu { get; set; }
        public VisibleCheckBox ChkVisible { get; set; }
        public ChangeTextMenuItem TsiChangeText { get; set; }
        public ChangeIconMenuItem TsiChangeIcon { get; set; }
        public WebSearchMenuItem TsiSearch { get; set; }
        public FilePropertiesMenuItem TsiFileProperties { get; set; }
        public FileLocationMenuItem TsiFileLocation { get; set; }
        public RegLocationMenuItem TsiRegLocation { get; set; }
        public DeleteMeMenuItem TsiDeleteMe { get; set; }
        public RegExportMenuItem TsiRegExport { get; set; }
        public ChangeCommandMenuItem TsiChangeCommand { get; set; }

        private void InitializeMenu()
        {
            var details = new ToolStripMenuItem(AppString.Menu.Details);
            var attributes = new ToolStripMenuItem(AppString.Menu.OtherAttributes);
            var beforeSeparator = new ToolStripMenuItem(AppString.Menu.BeforeSeparator);
            var editData = new ToolStripMenuItem(AppString.Menu.InitialData);
            TsiSearch = new WebSearchMenuItem(this);
            TsiChangeText = new ChangeTextMenuItem(this);
            TsiChangeIcon = new ChangeIconMenuItem(this);
            TsiChangeCommand = new ChangeCommandMenuItem(this);
            TsiFileLocation = new FileLocationMenuItem(this);
            TsiFileProperties = new FilePropertiesMenuItem(this);
            TsiRegLocation = new RegLocationMenuItem(this);
            TsiRegExport = new RegExportMenuItem(this);
            TsiDeleteMe = new DeleteMeMenuItem(this);
            TsiChangeCommand.CommandCanBeEmpty = true;

            var diagnostics = new ToolStripMenuItem("检查兼容性与重复项…");
            diagnostics.Click += (_, _) => ShowDiagnostics();
            ContextMenuStrip.Items.AddRange(new ToolStripItem[] {diagnostics, new ToolStripSeparator(), TsiChangeText,
                new ToolStripSeparator(), TsiChangeIcon, new ToolStripSeparator(), attributes,
                new ToolStripSeparator(), details, new ToolStripSeparator(), TsiDeleteMe });

            attributes.DropDownItems.AddRange(new[] { beforeSeparator, editData });

            details.DropDownItems.AddRange(new ToolStripItem[] { TsiSearch,
                new ToolStripSeparator(), TsiChangeCommand, TsiFileProperties,
                TsiFileLocation, TsiRegLocation, TsiRegExport });

            ContextMenuStrip.Opening += (sender, e) =>
            {
                editData.Visible = CanEditData;
                TsiChangeCommand.Visible = CanChangeCommand;
                beforeSeparator.Enabled = !DefaultBeforeSeparator;
                beforeSeparator.Checked = BeforeSeparator;
            };
            editData.Click += (sender, e) => EditInitialData();
            beforeSeparator.Click += (sender, e) => MoveWithSeparator(!beforeSeparator.Checked);
        }

        private void ShowDiagnostics()
        {
            try
            {
                string path = RegPath;
                RefreshHint();
                var conflict = RegistryEx.CompareShellNew(path);
                if(conflict != null)
                {
                    AppMessageBox.Show($"{Text}（{Extension}）\r\n{conflict.Report}\r\n\r\n"
                        + "如需保留启用项，请在禁用项的齿轮菜单选择“删除”。删除前会再次确认并保存快照。"
                        + "\r\n本次检查未修改任何内容。");
                    return;
                }
                var result = RegistryEx.InspectShellNewName($@"{RegistryEx.CLASSES_ROOT}\{Extension}", path);
                string report = result.Report + "\r\n\r\n开关只表示注册状态，不能保证资源管理器或 Directory Opus 会显示此项。";
                if(result.Repair == null)
                {
                    AppMessageBox.Show(report, icon: MessageBoxIcon.Information);
                    return;
                }
                if(AppMessageBox.Show(report + "\r\n\r\n要输入默认名称吗？下一步可预览并取消。",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes) return;
                using var dialog = new InputDialog { Title = $"补全 {Extension} 的文件类型名称", Text = result.Suggestion };
                if(dialog.ShowDialog() != DialogResult.OK) return;
                string name = dialog.Text.Trim();
                RegistryTreeOperations.ValidateShellNewName(name);
                if(AppMessageBox.Show($"将把以下注册表项的空白默认值补为“{name}”\r\n{result.Target}\r\n\r\n"
                    + "这会影响所有使用该类型的扩展名。系统级注册还可能影响其他用户。"
                    + "\r\n不会更改默认打开程序或 FriendlyTypeName。可在注册表历史中恢复。\r\n确定写入吗？",
                    MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                if(IsDisposed || Parent != Owner || path != RegPath) throw new IOException("选中项已变化，请刷新后重试。");
                result.Repair(name);
                RefreshHint();
                Text = ItemText;
                AppMessageBox.Show("已补全默认名称。请重新打开目标文件管理器的“新建”菜单核对效果。",
                    icon: MessageBoxIcon.Information);
            }
            catch(Exception error) { AppMessageBox.Show("检查或修复未完成，请刷新并核对历史。\r\n" + error.Message); }
        }

        private void EditInitialData()
        {
            if(!TryReadInitialText(RegPath, out string original)) return;
            if(AppMessageBox.Show(AppString.Message.EditInitialData,
                MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            using(InputDialog dlg = new InputDialog
            {
                Title = AppString.Menu.InitialData,
                Text = original
            })
            {
                if(dlg.ShowDialog() != DialogResult.OK) return;
                try { SaveInitialText(RegPath, original, dlg.Text); }
                catch(Exception error) { AppMessageBox.Show(error.Message); }
            }
        }

        public void SetSortabled(bool isLocked)
        {
            BtnMoveDown.Visible = BtnMoveUp.Visible = isLocked && CanSort;
        }

        private void MoveWithSeparator(bool isBefore)
        {
            try
            {
                BeforeSeparator = isBefore;
                Owner.SetItemIndex(this, Owner.GetItemIndex(Owner.Separator));
                if(ShellNewList.ShellNewLockItem.IsLocked) Owner.SaveSorting();
            }
            catch(Exception error)
            {
                AppMessageBox.Show("分隔线位置和排序可能只保存了一部分，请刷新核对操作历史。\r\n" + error.Message);
            }
        }

        public void DeleteMe()
        {
            RegistryEx.DeleteKeyTree(RegPath, true);
            AfterDelete();
        }

        public void AfterDelete()
        {
            try
            {
                using var alternate = RegistryEx.GetRegistryKey(BackupPath);
                if(alternate != null && Owner != null)
                    foreach(var item in Owner.Controls.OfType<ShellNewItem>())
                        if(item.RegPath.Equals(BackupPath, StringComparison.OrdinalIgnoreCase)) item.RefreshHint();
                if(alternate == null && ShellNewList.ShellNewLockItem.IsLocked)
                    Owner.RemoveFromSorting(Extension);
            }
            catch(Exception error)
            {
                throw new IOException("已删除选中的新建菜单项，但排序缓存未能同步。\r\n" + error.Message, error);
            }
        }
    }
}
