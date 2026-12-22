using ContextMenuX.Controls;
using ContextMenuX.Methods;
using ContextMenuX.Controls.Interfaces;
using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ContextMenuX.Controls
{
    sealed class OpenWithItem : MyListItem, IChkVisibleItem, IBtnShowMenuItem, ITsiTextItem,
        ITsiCommandItem, ITsiWebSearchItem, ITsiFilePathItem, ITsiRegPathItem, ITsiRegDeleteItem, ITsiRegExportItem
    {

        public OpenWithItem(string regPath) : this(regPath, null) { }

        internal OpenWithItem(string regPath, string filePath)
        {
            BtnShowMenu = new MenuButton(this, InitializeMenu);
            ChkVisible = new VisibleCheckBox(this);
            SetPath(regPath, filePath);
        }

        private string regPath;
        public string RegPath
        {
            get => regPath;
            set => SetPath(value, null);
        }

        private void SetPath(string path, string filePath)
        {
            regPath = path;
            this.ItemFilePath = filePath ?? ObjectPath.ExtractFilePath(ItemCommand);
            this.Text = this.ItemText;
            this.SetOwnedIcon(ItemIcon, AppImage.NotFound);
        }

        public string ValueName => null;
        private string ShellPath => RegistryEx.GetParentPath(RegPath);
        private string AppPath => RegistryEx.GetParentPath(RegistryEx.GetParentPath(ShellPath));
        private bool NameEquals => RegistryEx.GetKeyName(AppPath).Equals(Path.GetFileName(ItemFilePath), StringComparison.OrdinalIgnoreCase);
        private Icon ItemIcon
        {
            get
            {
                if(!File.Exists(ItemFilePath)) return null;
                try { return Icon.ExtractAssociatedIcon(ItemFilePath); }
                catch(Exception error) when(error is IOException or ArgumentException or UnauthorizedAccessException or ExternalException)
                {
                    Trace.WriteLine(error);
                    return null;
                }
            }
        }

        public string ItemText
        {
            get
            {
                string name = null;
                if(NameEquals)
                {
                    name = Registry.GetValue(AppPath, "FriendlyAppName", null)?.ToString();
                    name = ResourceString.GetDirectString(name);
                }
                if(string.IsNullOrEmpty(name) && File.Exists(ItemFilePath))
                {
                    try { name = FileVersionInfo.GetVersionInfo(ItemFilePath).FileDescription; }
                    catch(Exception error) when(error is IOException or ArgumentException or UnauthorizedAccessException or ExternalException)
                    { Trace.WriteLine(error); }
                }
                if(string.IsNullOrEmpty(name)) name = Path.GetFileName(ItemFilePath);
                if(string.IsNullOrEmpty(name)) name = RegistryEx.GetKeyName(AppPath);
                return name;
            }
            set => BeginTextEdit(out _)(value);
        }

        public Action<string> BeginTextEdit(out string initial)
        {
            var edit = RegistryEx.BeginValueEdit(AppPath, "FriendlyAppName");
            initial = edit.Text ?? Text;
            return value =>
            {
                RegistryEx.SaveEdits(edit.TextChange(AppPath, value));
                Text = ResourceString.GetDirectString(value);
            };
        }

        public string ItemCommand
        {
            get => RegistryEx.ReadRawText(RegPath, "");
            set => SaveCommand(value, BeginCommandEdit());
        }

        public RegistryTreeOperations.ValueEdit BeginCommandEdit() => RegistryEx.BeginValueEdit(RegPath, "");
        public void SaveCommand(string command, RegistryTreeOperations.ValueEdit edit)
        {
            if(!File.Exists(ItemFilePath)) throw new IOException(AppString.Message.FileNotExists);
            if(!string.Equals(ObjectPath.ExtractFilePath(command), ItemFilePath, StringComparison.OrdinalIgnoreCase))
                throw new IOException(AppString.Message.CannotChangePath);
            RegistryEx.SaveEdits(edit.TextChange(RegPath, command));
        }

        public bool ItemVisible
        {
            get => Registry.GetValue(AppPath, "NoOpenWith", null) == null;
            set
            {
                var edit = RegistryEx.BeginValueEdit(AppPath, "NoOpenWith");
                if(value == (edit.Before == null)) return;
                RegistryEx.SaveEdits(edit.Change(value ? null : "", edit.Before?.Kind ?? RegistryValueKind.String));
            }
        }

        public string SearchText => $"{AppString.SideBar.OpenWith} {Text}";
        public string ItemFilePath { get; private set; }

        public VisibleCheckBox ChkVisible { get; set; }
        public MenuButton BtnShowMenu { get; set; }
        public ChangeTextMenuItem TsiChangeText { get; set; }
        public ChangeCommandMenuItem TsiChangeCommand { get; set; }
        public WebSearchMenuItem TsiSearch { get; set; }
        public FilePropertiesMenuItem TsiFileProperties { get; set; }
        public FileLocationMenuItem TsiFileLocation { get; set; }
        public RegLocationMenuItem TsiRegLocation { get; set; }
        public DeleteMeMenuItem TsiDeleteMe { get; set; }
        public RegExportMenuItem TsiRegExport { get; set; }

        private void InitializeMenu()
        {
            var details = new ToolStripMenuItem(AppString.Menu.Details);
            TsiChangeText = new ChangeTextMenuItem(this);
            TsiChangeCommand = new ChangeCommandMenuItem(this);
            TsiSearch = new WebSearchMenuItem(this);
            TsiFileProperties = new FilePropertiesMenuItem(this);
            TsiFileLocation = new FileLocationMenuItem(this);
            TsiRegLocation = new RegLocationMenuItem(this);
            TsiRegExport = new RegExportMenuItem(this);
            TsiDeleteMe = new DeleteMeMenuItem(this);

            ContextMenuStrip.Items.AddRange(new ToolStripItem[] { TsiChangeText,
                new ToolStripSeparator(), details, new ToolStripSeparator(), TsiDeleteMe });

            details.DropDownItems.AddRange(new ToolStripItem[] { TsiSearch, new ToolStripSeparator(),
                TsiChangeCommand, TsiFileProperties, TsiFileLocation, TsiRegLocation, TsiRegExport });

            ContextMenuStrip.Opening += (sender, e) =>
            {
                bool fileExists = File.Exists(ItemFilePath);
                TsiChangeText.Enabled = NameEquals;
                TsiChangeCommand.Enabled = fileExists;
                TsiFileLocation.Visible = fileExists;
            };
        }

        public void DeleteMe()
        {
            // Other verbs, file associations and metadata belong to the application.
            RegistryEx.DeleteKeyTree(RegPath, true);
        }
    }
}
