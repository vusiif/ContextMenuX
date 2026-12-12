using ContextMenuX.Methods;
using ContextMenuX.Controls.Interfaces;
using Microsoft.Win32;
using System;
using System.Windows.Forms;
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
                if(!value)
                {
                    RegistryEx.DeleteKeyTree(RegPath);
                    return;
                }

                var plan = EnhanceMenuPlan.Build(ItemXE);
                bool userRule = XmlDicHelper.EnhanceMenusDic.Count > 1 &&
                    ReferenceEquals(ItemXE.OwnerDocument, XmlDicHelper.EnhanceMenusDic[1]);
                if(userRule || plan.FirstScript != null)
                {
                    string source = userRule ? AppConfig.UserEnhanceMenusDic : "程序内置规则";
                    string scripts = plan.FirstScript == null ? "" :
                        "\r\n以下文件将写入或替换，请确认目录可信：\r\n" + string.Join("\r\n", plan.ScriptPaths);
                    if(AppMessageBox.Show($"规则来源：{source}\r\n将创建菜单：{RegPath}{scripts}\r\n仅启用你信任的命令。是否继续？",
                        MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                }
                plan.Create(RegPath);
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
