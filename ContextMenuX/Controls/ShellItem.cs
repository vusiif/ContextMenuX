using ContextMenuX.Controls;
using ContextMenuX.Methods;
using ContextMenuX.Controls.Interfaces;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace ContextMenuX.Controls
{
    class ShellItem : MyListItem, IChkVisibleItem, IBtnShowMenuItem, ITsiTextItem, ITsiCommandItem, IProtectOpenItem,
        ITsiIconItem, ITsiWebSearchItem, ITsiFilePathItem, ITsiRegPathItem, ITsiRegDeleteItem, ITsiRegExportItem
    {
        /// <summary>Shell公共引用子菜单注册表项路径</summary>
        public const string CommandStorePath = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell";

        private const string OpenInNewWindowPath = @"HKEY_CLASSES_ROOT\Folder\shell\opennewwindow";

        /// <summary>Shell类型菜单特殊注册表项名默认名称</summary>
        /// <remarks>字符串资源在windows.storage.dll里面</remarks>
        private static readonly Dictionary<string, int> DefaultNameIndexs
            = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                { "open", 8496 }, { "edit", 8516 }, { "print", 8497 }, { "find", 8503 },
                { "play", 8498 }, { "runas", 8505 }, { "explore", 8502 }, { "preview", 8499 }
            };

        /// <summary>菜单项目在菜单中出现的位置</summary>
        enum Positions { Default, Top, Bottom }

        // Submenu editors customize the menu immediately after construction.
        public ShellItem(string regPath) : this(regPath, deferMenu: false) { }

        internal ShellItem(string regPath, bool deferMenu)
        {
            BtnShowMenu = new MenuButton(this, deferMenu ? InitializeMenu : null);
            ChkVisible = new VisibleCheckBox(this);
            ChkVisible.PreCheckChanging += () => !ChkVisible.Checked || TryProtectOpenItem();
            BtnSubItems.MouseDown += (sender, e) => ShowSubItems();
            ToolTipBox.SetToolTip(BtnSubItems, AppString.Tip.EditSubItems);
            this.AddCtr(BtnSubItems);
            if(!deferMenu) InitializeMenu();
            this.RegPath = regPath;
        }

        private string regPath;
        public string RegPath
        {
            get => regPath;
            set
            {
                regPath = value;
                this.Text = this.ItemText;
                RefreshIcon();
                BtnSubItems.Visible = IsMultiItem;
            }
        }

        public string ValueName => null;
        public string SearchText => Text;
        private string CommandPath => $@"{RegPath}\command";
        public string KeyName => RegistryEx.GetKeyName(RegPath);
        protected virtual bool IsSubItem => false;
        private bool IsOpenItem => KeyName.ToLower() == "open";
        public string ItemFilePath => GuidInfo.GetFilePath(Guid) ?? ObjectPath.ExtractFilePath(ItemCommand);
        private bool HasIcon => !IconLocation.IsNullOrWhiteSpace() || HasLUAShield;

        private bool IsMultiItem
        {
            get
            {
                object value = Registry.GetValue(RegPath, "SubCommands", null);
                if(value != null) return true;
                value = Registry.GetValue(RegPath, "ExtendedSubCommandsKey", null);
                if(!string.IsNullOrEmpty(value?.ToString())) return true;
                return false;
            }
        }

        private bool ShowAsDisabledIfHidden
        {
            get => Registry.GetValue(RegPath, "ShowAsDisabledIfHidden", null) != null;
            set => SetVisibility(ItemVisible, value);
        }

        private string menuPath;

        private void EnsureMenuPath(string path)
        {
            if(!string.Equals(path, RegPath, StringComparison.OrdinalIgnoreCase))
                throw new IOException("菜单位置已变化，请刷新后重试。");
        }

        private RegistryTreeOperations.ValueEdit ReadMenuEdit(ToolStripMenuItem item, string name)
        {
            try
            {
                var edit = RegistryEx.BeginValueEdit(RegPath, name);
                item.Tag = edit;
                return edit;
            }
            catch(Exception error) when(error is IOException or InvalidOperationException or NotSupportedException
                or UnauthorizedAccessException or System.Security.SecurityException)
            {
                // A readable merged registration may not have a single writable source.
                item.Tag = error;
                return null;
            }
        }

        private static RegistryTreeOperations.ValueEdit GetMenuEdit(ToolStripMenuItem item) =>
            item.Tag as RegistryTreeOperations.ValueEdit ?? throw new IOException(
                (item.Tag as Exception)?.Message ?? "菜单属性未读取，请刷新后重试。");

        private void ReadFlag(ToolStripMenuItem item, string name)
        {
            var edit = ReadMenuEdit(item, name);
            item.Checked = edit == null ? Registry.GetValue(RegPath, name, null) != null : edit.Before != null;
        }

        private void ToggleFlag(ToolStripMenuItem item, bool protectWhenRemoving)
        {
            string path = menuPath;
            var edit = GetMenuEdit(item);
            bool enable = edit.Before == null;
            if((enable || protectWhenRemoving) && !TryProtectOpenItem()) return;
            EnsureMenuPath(path);
            RegistryEx.SaveEdits(edit.Change(enable ? "" : null, edit.Before?.Kind ?? RegistryValueKind.String));
        }

        private void SetPosition(Positions position)
        {
            EnsureMenuPath(menuPath);
            string value = position switch
            {
                Positions.Top => "top",
                Positions.Bottom => "bottom",
                _ => null
            };
            RegistryEx.SaveEdits(GetMenuEdit(TsiPosition).TextChange(RegPath, value));
        }

        private void ToggleDisabledDisplay()
        {
            string path = menuPath;
            bool previous = TsiShowAsDisabled.Checked;
            if(!TryProtectOpenItem()) return;
            EnsureMenuPath(path);
            if(ShowAsDisabledIfHidden != previous)
                throw new IOException("菜单显示设置已变化，请刷新后重试。");
            ShowAsDisabledIfHidden = !previous;
        }

        private void SetVisibility(bool visible, bool? showDisabled = null) =>
            RegistryEx.SetShellVisibility(RegPath, visible, IsSubItem,
                RegPath.StartsWith(OpenInNewWindowPath, StringComparison.OrdinalIgnoreCase), showDisabled);

        public bool ItemVisible
        {
            get
            {
                if(WinOsVersion.Current >= WinOsVersion.Win10_1703
                    && Registry.GetValue(RegPath, "HideBasedOnVelocityId", null) is int id
                    && id == RegistryTreeOperations.HiddenVelocityId) return false;
                if(IsSubItem) return true;
                if(Registry.GetValue(RegPath, "LegacyDisable", null) != null) return false;
                if(Registry.GetValue(RegPath, "ProgrammaticAccessOnly", null) != null) return false;
                return WinOsVersion.Current <= WinOsVersion.Vista
                    || Registry.GetValue(RegPath, "CommandFlags", null) is not int flags
                    || (flags & RegistryTreeOperations.HiddenCommandFlag) == 0;
            }
            set => SetVisibility(value);
        }

        public string ItemText
        {
            get
            {
                string name;
                //菜单名称优先级别：MUIVerb > 默认值 > 特殊键值名 > 项名
                List<string> valueNames = new List<string> { "MUIVerb" };
                if(!IsMultiItem) valueNames.Add("");//多级母菜单不支持使用默认值作为名称
                foreach(string valueName in valueNames)
                {
                    name = Registry.GetValue(RegPath, valueName, null)?.ToString();
                    name = ResourceString.GetDirectString(name);
                    if(!string.IsNullOrEmpty(name)) return name;
                }
                if(DefaultNameIndexs.TryGetValue(KeyName, out int index))
                {
                    name = $"@windows.storage.dll,-{index}";
                    name = ResourceString.GetDirectString(name);
                    if(!string.IsNullOrEmpty(name)) return name;
                }
                return KeyName;
            }
            set => BeginTextEdit(out _)(value);
        }

        public Action<string> BeginTextEdit(out string initial)
        {
            var edit = RegistryEx.BeginValueEdit(RegPath, "MUIVerb");
            initial = edit.Text ?? Text;
            return value =>
            {
                string display = ResourceString.GetDirectString(value);
                if(display.Length >= 80)
                {
                    AppMessageBox.Show(AppString.Message.TextLengthCannotExceed80);
                    return;
                }
                RegistryEx.SaveEdits(edit.TextChange(RegPath, value));
                Text = display;
            };
        }

        public string ItemCommand
        {
            get => IsMultiItem ? null : RegistryEx.ReadRawText(CommandPath, "");
            set => SaveCommand(value, BeginCommandEdit());
        }

        public RegistryTreeOperations.ValueEdit BeginCommandEdit() => RegistryEx.BeginValueEdit(CommandPath, "", false);
        public void SaveCommand(string command, RegistryTreeOperations.ValueEdit edit)
        {
            if(!TryProtectOpenItem()) return;
            using var parent = RegistryEx.GetRegistryKey(RegPath);
            if(parent == null || IsMultiItem) throw new IOException("菜单已消失或改为子菜单，请刷新后重试。");
            RegistryEx.SaveEdits(edit.TextChange(CommandPath, command));
            if(!HasIcon) RefreshIcon();
        }

        private bool HasLUAShield => Registry.GetValue(RegPath, "HasLUAShield", null) != null;

        public string IconLocation
        {
            get => RegistryEx.ReadRawText(RegPath, "Icon");
            set => RegistryEx.SaveEdits(RegistryEx.BeginValueEdit(RegPath, "Icon").TextChange(RegPath, value));
        }

        public Action<string, int> BeginIconEdit() => ChangeIconMenuItem.EditRegistryIcon(() => RegPath, "Icon");

        public string IconPath { get; set; }
        public int IconIndex { get; set; }
        public Icon ItemIcon
        {
            get
            {
                //菜单图标优先级别：Icon > HasLUAShield
                //只要有Icon键值，不论数据是否为空，HasLUAShield键值就不起作用
                Icon icon;
                string iconPath;
                int iconIndex;
                if(IconLocation != null)
                {
                    icon = ResourceIcon.GetIcon(IconLocation, out iconPath, out iconIndex);
                    if(icon == null && Path.GetExtension(iconPath)?.ToLower() == ".exe")//文件不存在，或为没有图标的exe文件
                        icon = ResourceIcon.GetIcon(iconPath = "imageres.dll", iconIndex = -15);//不含图标的默认exe图标
                }
                else if(HasLUAShield)
                    icon = ResourceIcon.GetIcon(iconPath = "imageres.dll", iconIndex = -78);//管理员小盾牌图标
                else icon = ResourceIcon.GetIcon(iconPath = ItemFilePath, iconIndex = 0);//文件第一个图标
                if(icon == null) icon = ResourceIcon.GetExtensionIcon(iconPath = ItemFilePath)//文件类型图标
                        ?? ResourceIcon.GetIcon(iconPath = "imageres.dll", iconIndex = -2);//图标资源不存在，白纸图标
                IconPath = iconPath;
                IconIndex = iconIndex;
                return icon;
            }
        }

        private Guid Guid
        {
            get
            {
                Dictionary<string, string> keyValues = new Dictionary<string, string>
                {
                    { CommandPath , "DelegateExecute" },
                    { $@"{RegPath}\DropTarget" , "CLSID" },
                    { RegPath , "ExplorerCommandHandler" },
                };
                foreach(var item in keyValues)
                {
                    string value = Registry.GetValue(item.Key, item.Value, null)?.ToString();
                    if(GuidEx.TryParse(value, out Guid guid)) return guid;
                }
                return Guid.Empty;
            }
        }

        public VisibleCheckBox ChkVisible { get; set; }
        public MenuButton BtnShowMenu { get; set; }
        public ChangeTextMenuItem TsiChangeText { get; set; }
        public ChangeIconMenuItem TsiChangeIcon { get; set; }
        public ChangeCommandMenuItem TsiChangeCommand { get; set; }
        public WebSearchMenuItem TsiSearch { get; set; }
        public FilePropertiesMenuItem TsiFileProperties { get; set; }
        public FileLocationMenuItem TsiFileLocation { get; set; }
        public RegLocationMenuItem TsiRegLocation { get; set; }
        public DeleteMeMenuItem TsiDeleteMe { get; set; }
        public RegExportMenuItem TsiRegExport { get; set; }

        protected readonly PictureButton BtnSubItems = new PictureButton(AppImage.SubItems);
        ToolStripMenuItem TsiItemIcon;
        ToolStripMenuItem TsiDeleteIcon;
        ToolStripMenuItem TsiShieldIcon;
        ToolStripMenuItem TsiPosition;
        ToolStripMenuItem TsiDefault;
        ToolStripMenuItem TsiSetTop;
        ToolStripMenuItem TsiSetBottom;
        ToolStripMenuItem TsiOnlyWithShift;
        ToolStripMenuItem TsiOnlyInExplorer;
        ToolStripMenuItem TsiNoWorkDir;
        ToolStripMenuItem TsiNeverDefault;
        ToolStripMenuItem TsiShowAsDisabled;
        ToolStripMenuItem TsiClsidLocation;

        private void InitializeMenu()
        {
            var attributes = new ToolStripMenuItem(AppString.Menu.OtherAttributes);
            TsiItemIcon = new ToolStripMenuItem(AppString.Menu.ItemIcon);
            TsiDeleteIcon = new ToolStripMenuItem(AppString.Menu.DeleteIcon);
            TsiShieldIcon = new ToolStripMenuItem(AppString.Menu.ShieldIcon);
            TsiPosition = new ToolStripMenuItem(AppString.Menu.ItemPosition);
            TsiDefault = new ToolStripMenuItem(AppString.Menu.SetDefault);
            TsiSetTop = new ToolStripMenuItem(AppString.Menu.SetTop);
            TsiSetBottom = new ToolStripMenuItem(AppString.Menu.SetBottom);
            TsiOnlyWithShift = new ToolStripMenuItem(AppString.Menu.OnlyWithShift);
            TsiOnlyInExplorer = new ToolStripMenuItem(AppString.Menu.OnlyInExplorer);
            TsiNoWorkDir = new ToolStripMenuItem(AppString.Menu.NoWorkingDirectory);
            TsiNeverDefault = new ToolStripMenuItem(AppString.Menu.NeverDefault);
            var details = new ToolStripMenuItem(AppString.Menu.Details);
            TsiShowAsDisabled = new ToolStripMenuItem(AppString.Menu.ShowAsDisabledIfHidden);
            TsiClsidLocation = new ToolStripMenuItem(AppString.Menu.ClsidLocation);

            TsiChangeText = new ChangeTextMenuItem(this);
            TsiChangeCommand = new ChangeCommandMenuItem(this);
            TsiChangeIcon = new ChangeIconMenuItem(this);
            TsiSearch = new WebSearchMenuItem(this);
            TsiFileLocation = new FileLocationMenuItem(this);
            TsiFileProperties = new FilePropertiesMenuItem(this);
            TsiRegLocation = new RegLocationMenuItem(this);
            TsiRegExport = new RegExportMenuItem(this);
            TsiDeleteMe = new DeleteMeMenuItem(this);

            ContextMenuStrip.Items.AddRange(new ToolStripItem[] { TsiChangeText, new ToolStripSeparator(), TsiItemIcon,
                TsiPosition, attributes, new ToolStripSeparator(), details, new ToolStripSeparator(), TsiDeleteMe});

            TsiItemIcon.DropDownItems.AddRange(new ToolStripItem[] { TsiChangeIcon, TsiDeleteIcon, TsiShieldIcon });

            TsiPosition.DropDownItems.AddRange(new ToolStripItem[] { TsiDefault, TsiSetTop, TsiSetBottom });

            attributes.DropDownItems.AddRange(new ToolStripItem[] { TsiOnlyWithShift, TsiOnlyInExplorer,
                TsiNoWorkDir, TsiNeverDefault, TsiShowAsDisabled });

            details.DropDownItems.AddRange(new ToolStripItem[] { TsiSearch, new ToolStripSeparator(),
                TsiChangeCommand, TsiFileProperties, TsiFileLocation, TsiRegLocation, TsiRegExport, TsiClsidLocation});

            TsiDeleteIcon.Click += (sender, e) => UpdateIcon(DeleteIcon);
            TsiSetTop.Click += (sender, e) => ChangeMenuProperty(() => SetPosition(Positions.Top));
            TsiSetBottom.Click += (sender, e) => ChangeMenuProperty(() => SetPosition(Positions.Bottom));
            TsiDefault.Click += (sender, e) => ChangeMenuProperty(() => SetPosition(Positions.Default));
            TsiOnlyInExplorer.Click += (sender, e) => ChangeMenuProperty(() => ToggleFlag(TsiOnlyInExplorer, false));
            TsiOnlyWithShift.Click += (sender, e) => ChangeMenuProperty(() => ToggleFlag(TsiOnlyWithShift, false));
            TsiNoWorkDir.Click += (sender, e) => ChangeMenuProperty(() => ToggleFlag(TsiNoWorkDir, true));
            TsiNeverDefault.Click += (sender, e) => ChangeMenuProperty(() => ToggleFlag(TsiNeverDefault, true));
            TsiShowAsDisabled.Click += (sender, e) => ChangeMenuProperty(ToggleDisabledDisplay);
            TsiClsidLocation.Click += (sender, e) => ExternalProgram.JumpRegEdit(GuidInfo.GetClsidPath(Guid), null, AppConfig.OpenMoreRegedit);
            ContextMenuStrip.Opening += (sender, e) =>
            {
                try { RefreshMenuItem(); }
                catch(Exception error)
                {
                    e.Cancel = true;
                    AppMessageBox.Show("无法读取菜单属性，请刷新核对。\r\n" + error.Message);
                }
            };
            TsiShieldIcon.Click += (sender, e) => UpdateIcon(UseShieldIcon);
        }

        private void ChangeMenuProperty(Action change)
        {
            string failure = null;
            try { change(); }
            catch(Exception error) { failure = error.Message; }
            try
            {
                RefreshMenuItem();
                ChkVisible.SetCheckedWithoutNotify(ItemVisible);
            }
            catch(Exception error)
            {
                ChkVisible.Enabled = false;
                failure = (failure == null ? "" : failure + "\r\n") + "无法读回菜单属性。\r\n" + error.Message;
            }
            if(failure != null) AppMessageBox.Show("菜单属性操作后请刷新核对实际状态。\r\n" + failure);
        }

        private void RefreshIcon()
        {
            if(HasIcon)
            {
                SetOwnedIcon(ItemIcon, AppImage.NotFound);
                return;
            }

            using Icon icon = ItemIcon;
            using Bitmap bitmap = icon?.ToBitmap();
            SetOwnedImage((bitmap ?? AppImage.NotFound)?.ToTransparent());
        }

        private void UpdateIcon(Action change)
        {
            try { change(); }
            catch(Exception error) { AppMessageBox.Show("图标修改未完成，请刷新核对。\r\n" + error.Message); }
        }

        private void DeleteIcon()
        {
            var icon = RegistryEx.BeginValueEdit(RegPath, "Icon");
            var shield = RegistryEx.BeginValueEdit(RegPath, "HasLUAShield");
            RegistryEx.SaveEdits(icon.TextChange(RegPath, null), shield.TextChange(RegPath, null));
            RefreshIcon();
        }

        private void UseShieldIcon()
        {
            bool flag = !TsiShieldIcon.Checked;
            var shield = RegistryEx.BeginValueEdit(RegPath, "HasLUAShield");
            if((shield.Before != null) != TsiShieldIcon.Checked)
                throw new IOException("盾牌图标设置已变化，请刷新后重试。");
            RegistryEx.SaveEdits(shield.TextChange(RegPath, flag ? "" : null));
            TsiShieldIcon.Checked = flag;
            if(IconLocation == null)
            {
                if(flag)
                {
                    this.Image = AppImage.Shield;
                    this.IconPath = "imageres.dll";
                    this.IconIndex = -78;
                }
                else
                {
                    RefreshIcon();
                }
            }
        }

        private void RefreshMenuItem()
        {
            menuPath = null;
            using(var key = RegistryEx.GetRegistryKey(RegPath))
                if(key == null) throw new IOException("菜单已不存在，请刷新后重试。");
            TsiOnlyWithShift.Visible = !IsSubItem;
            TsiDeleteMe.Enabled = !(IsOpenItem && AppConfig.ProtectOpenItem);
            ReadFlag(TsiNoWorkDir, "NoWorkingDirectory");
            TsiShowAsDisabled.Visible = WinOsVersion.Current >= WinOsVersion.Win10_1703;
            TsiShowAsDisabled.Checked = this.ShowAsDisabledIfHidden;
            TsiChangeCommand.Visible = !IsMultiItem && Guid.Equals(Guid.Empty);
            TsiClsidLocation.Visible = GuidInfo.GetClsidPath(Guid) != null;
            if(!IsSubItem) ReadFlag(TsiOnlyWithShift, "Extended");

            if(WinOsVersion.Current >= WinOsVersion.Vista)
            {
                TsiItemIcon.Visible = true;
                TsiPosition.Visible = !IsSubItem;
                TsiOnlyInExplorer.Visible = !IsSubItem;
                TsiNeverDefault.Visible = !IsSubItem;
                if(this.HasIcon)
                {
                    TsiChangeIcon.Text = AppString.Menu.ChangeIcon;
                    TsiDeleteIcon.Visible = true;
                }
                else
                {
                    TsiChangeIcon.Text = AppString.Menu.AddIcon;
                    TsiDeleteIcon.Visible = false;
                }
                TsiShieldIcon.Checked = HasLUAShield;

                if(!IsSubItem)
                {
                    ReadFlag(TsiOnlyInExplorer, "OnlyInBrowserWindow");
                    ReadFlag(TsiNeverDefault, "NeverDefault");
                    var positionEdit = ReadMenuEdit(TsiPosition, "Position");
                    string position = positionEdit == null ? Registry.GetValue(RegPath, "Position", null) as string
                        : positionEdit.Data as string;
                    if(positionEdit?.Before?.Kind == RegistryValueKind.ExpandString && position != null)
                        position = Environment.ExpandEnvironmentVariables(position);
                    TsiSetTop.Checked = string.Equals(position, "top", StringComparison.OrdinalIgnoreCase);
                    TsiSetBottom.Checked = string.Equals(position, "bottom", StringComparison.OrdinalIgnoreCase);
                    TsiDefault.Checked = !TsiSetTop.Checked && !TsiSetBottom.Checked;
                }
            }
            else
            {
                TsiItemIcon.Visible = false;
                TsiPosition.Visible = false;
                TsiOnlyInExplorer.Visible = false;
                TsiNeverDefault.Visible = false;
            }
            menuPath = RegPath;
        }

        private void ShowSubItems()
        {
            if(WinOsVersion.Current == WinOsVersion.Vista)
            {
                AppMessageBox.Show(AppString.Message.VistaUnsupportedMulti);
                return;
            }
            using(ShellSubMenuDialog dlg = new ShellSubMenuDialog())
            {
                dlg.Text = AppString.Dialog.EditSubItems.Replace("%s", this.Text);
                using Icon icon = ResourceIcon.GetIcon(IconPath, IconIndex);
                dlg.Icon = icon;
                dlg.ParentPath = this.RegPath;
                dlg.ShowDialog();
            }
        }

        public bool TryProtectOpenItem()
        {
            if(!IsOpenItem) return true;
            if(!AppConfig.ProtectOpenItem) return true;
            return AppMessageBox.Show(AppString.Message.PromptIsOpenItem, MessageBoxButtons.YesNo) == DialogResult.Yes;
        }

        public virtual void DeleteMe()
        {
            RegistryEx.DeleteKeyTree(this.RegPath, true);
        }
    }
}
