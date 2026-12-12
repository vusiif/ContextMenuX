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
     *   以上三个条件缺一不可，否则菜单不成立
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

        public string ItemText
        {
            get
            {
                string name = ResolveMenuText(Registry.GetValue(RegPath, "MenuText", null)?.ToString());
                if(name != null) return name;
                name = Registry.GetValue(DefaultOpenModePath, "FriendlyTypeName", null)?.ToString();
                name = ResourceString.GetDirectString(name);
                if(!string.IsNullOrEmpty(name)) return name;
                name = Registry.GetValue(DefaultOpenModePath, "", null)?.ToString();
                if(!string.IsNullOrEmpty(name)) return name;
                return null;
            }
            set
            {
                RegistryEx.DeleteValue(RegPath, "MenuText");
                RegistryEx.SetValue(DefaultOpenModePath, "FriendlyTypeName", value);
                this.Text = ResourceString.GetDirectString(value);
            }
        }

        public string IconLocation
        {
            get
            {
                string value = Registry.GetValue(RegPath, "IconPath", null)?.ToString();
                if(!value.IsNullOrWhiteSpace()) return value;
                value = Registry.GetValue($@"{OpenModePath}\DefaultIcon", "", null)?.ToString();
                if(!value.IsNullOrWhiteSpace()) return value;
                return ItemFilePath;
            }
            set => RegistryEx.SetValue(RegPath, "IconPath", value);
        }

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
            get => Registry.GetValue(RegPath, "Command", null)?.ToString();
            set
            {
                if(value.IsNullOrWhiteSpace())
                {
                    if(Registry.GetValue(RegPath, "NullFile", null) != null)
                    {
                        RegistryEx.DeleteValue(RegPath, "Command");
                    }
                }
                else
                {
                    RegistryEx.SetValue(RegPath, "Command", value);
                }
            }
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

            ContextMenuStrip.Items.AddRange(new ToolStripItem[] {TsiChangeText,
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
            try
            {
                using var alternate = RegistryEx.GetRegistryKey(BackupPath);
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
