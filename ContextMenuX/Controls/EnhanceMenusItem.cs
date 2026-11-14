using ContextMenuX.Methods;
using ContextMenuX.Controls.Interfaces;
using Microsoft.Win32;
using System;
using System.Xml;

namespace ContextMenuX.Controls
{
    sealed class EnhanceShellItem : FoldSubItem, IChkVisibleItem
    {
        public string RegPath { get; set; }
        public XmlElement ItemXE { get; set; }
        public VisibleCheckBox ChkVisible { get; set; }

        public bool ItemVisible
        {
            get
            {
                using(RegistryKey key = RegistryEx.GetRegistryKey(RegPath))
                    return key != null;
            }
            set
            {
                if(value) EnhanceMenuPlan.Build(ItemXE).Create(RegPath);
                else RegistryEx.DeleteKeyTree(RegPath);
            }
        }

        public EnhanceShellItem()
        {
            ChkVisible = new VisibleCheckBox(this);
            this.Indent();
        }

    }

    sealed class EnhanceShellExItem : FoldSubItem, IChkVisibleItem
    {
        public string RegPath => $@"{ShellExPath}\ContextMenuHandlers\{DefaultKeyName}";
        public string ShellExPath { get; set; }
        public string DefaultKeyName { get; set; }
        public Guid Guid { get; set; }
        public VisibleCheckBox ChkVisible { get; set; }

        public bool ItemVisible
        {
            get => RegistryEx.IsShellExtensionVisible(ShellExPath, Guid);
            set => RegistryEx.SetShellExtensionVisible(ShellExPath, DefaultKeyName, Guid, value);
        }

        public EnhanceShellExItem()
        {
            ChkVisible = new VisibleCheckBox(this);
            this.Indent();
        }
    }
}
