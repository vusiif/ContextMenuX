using ContextMenuX.Methods;
using System;
using System.Collections.Generic;
using System.Xml;

namespace ContextMenuX.Controls
{
    sealed class EnhanceMenusList : SwitchDicList
    {
        public string ScenePath { get; set; }

        internal override IEnumerable<object> LoadSteps()
        {
            AddSwitchItem();
            int index = this.UseUserDic ? 1 : 0;
            XmlDocument doc = XmlDicHelper.EnhanceMenusDic[index];
            if(doc?.DocumentElement == null) yield break;
            foreach(XmlNode xn in doc.DocumentElement.ChildNodes)
            {
                yield return null;
                FoldGroupItem groupItem = null;
                try
                {
                    string text = null;
                    string path = xn.SelectSingleNode("RegPath")?.InnerText;
                    foreach(XmlElement textXE in xn.SelectNodes("Text"))
                    {
                        if(XmlDicHelper.JudgeCulture(textXE))
                        {
                            text = ResourceString.GetDirectString(textXE.GetAttribute("Value"));
                        }
                    }
                    if(string.IsNullOrEmpty(path) || string.IsNullOrEmpty(text)) continue;
                    if(!string.IsNullOrEmpty(this.ScenePath) && !path.Equals(this.ScenePath, StringComparison.OrdinalIgnoreCase)) continue;

                    string iconLocation = xn.SelectSingleNode("Icon")?.InnerText;
                    groupItem = new FoldGroupItem(path, ObjectPath.PathType.Registry)
                    {
                        Text = text
                    };
                    groupItem.SetOwnedIcon(ResourceIcon.GetIcon(iconLocation), AppImage.NotFound);
                    this.AddItem(groupItem);
                }
                catch
                {
                    groupItem?.Dispose();
                    continue;
                }

                int beforeItems = Controls.Count;
                foreach(XmlElement item in xn.SelectNodes("Shell[1]/Item"))
                {
                    yield return null;
                    LoadShellItem(item, groupItem);
                }
                foreach(XmlElement item in xn.SelectNodes("ShellEx[1]/Item"))
                {
                    yield return null;
                    LoadShellExItem(item, groupItem);
                }
                groupItem.Visible = Controls.Count > beforeItems;
            }
        }

        private void LoadShellItem(XmlElement itemXE, FoldGroupItem groupItem)
        {
            EnhanceShellItem item = null;
            try
            {
                if(!XmlDicHelper.FileExists(itemXE)) return;
                if(!XmlDicHelper.JudgeCulture(itemXE)) return;
                if(!XmlDicHelper.JudgeOSVersion(itemXE)) return;
                string keyName = itemXE.GetAttribute("KeyName");
                if(keyName.IsNullOrWhiteSpace()) return;
                item = new EnhanceShellItem()
                {
                    RegPath = $@"{groupItem.GroupPath}\shell\{keyName}",
                    FoldGroupItem = groupItem,
                    ItemXE = itemXE
                };
                foreach(XmlElement szXE in itemXE.SelectNodes("Value/REG_SZ"))
                {
                    if(!XmlDicHelper.JudgeCulture(szXE)) continue;
                    if(szXE.HasAttribute("MUIVerb")) item.Text = ResourceString.GetDirectString(szXE.GetAttribute("MUIVerb"));
                    if(szXE.HasAttribute("Icon")) item.SetOwnedIcon(ResourceIcon.GetIcon(szXE.GetAttribute("Icon")));
                    else if(szXE.HasAttribute("HasLUAShield")) item.Image = AppImage.Shield;
                }
                if(item.Image == null)
                {
                    XmlElement cmdXE = (XmlElement)itemXE.SelectSingleNode("SubKey/Command");
                    if(cmdXE != null)
                    {
                        string template = cmdXE.HasAttribute("Default") ? cmdXE.GetAttribute("Default")
                            : cmdXE.SelectSingleNode("FileName")?.InnerText;
                        item.SetOwnedIcon(ResourceIcon.GetIcon(ObjectPath.ExtractFilePath(template)));
                    }
                }
                if(item.Image == null) item.Image = AppImage.NotFound;
                if(item.Text.IsNullOrWhiteSpace()) item.Text = keyName;
                string tip = "";
                foreach(XmlElement tipXE in itemXE.SelectNodes("Tip"))
                {
                    if(XmlDicHelper.JudgeCulture(tipXE)) tip = tipXE.GetAttribute("Value");
                }
                if(itemXE.GetElementsByTagName("CreateFile").Count > 0)
                {
                    if(!tip.IsNullOrWhiteSpace()) tip += "\n";
                    tip += AppString.Tip.CommandFiles;
                }
                ToolTipBox.SetToolTip(item.ChkVisible, tip);
                this.AddItem(item);
            }
            catch { item?.Dispose(); }
        }

        private void LoadShellExItem(XmlElement itemXN, FoldGroupItem groupItem)
        {
            EnhanceShellExItem item = null;
            try
            {
                if(!XmlDicHelper.FileExists(itemXN)) return;
                if(!XmlDicHelper.JudgeCulture(itemXN)) return;
                if(!XmlDicHelper.JudgeOSVersion(itemXN)) return;
                if(!GuidEx.TryParse(itemXN.SelectSingleNode("Guid")?.InnerText, out Guid guid)) return;
                item = new EnhanceShellExItem
                {
                    FoldGroupItem = groupItem,
                    ShellExPath = $@"{groupItem.GroupPath}\ShellEx",
                    DefaultKeyName = itemXN.SelectSingleNode("KeyName")?.InnerText,
                    Guid = guid
                };
                item.SetOwnedIcon(ResourceIcon.GetIcon(itemXN.SelectSingleNode("Icon")?.InnerText), AppImage.SystemFile);
                foreach(XmlNode textXE in itemXN.SelectNodes("Text"))
                {
                    if(XmlDicHelper.JudgeCulture(textXE))
                    {
                        item.Text = ResourceString.GetDirectString(textXE.InnerText);
                    }
                }
                if(item.Text.IsNullOrWhiteSpace()) item.Text = GuidInfo.GetText(guid);
                if(item.DefaultKeyName.IsNullOrWhiteSpace()) item.DefaultKeyName = guid.ToString("B");
                string tip = "";
                foreach(XmlElement tipXE in itemXN.SelectNodes("Tip"))
                {
                    if(XmlDicHelper.JudgeCulture(tipXE)) tip = tipXE.GetAttribute("Text");
                }
                ToolTipBox.SetToolTip(item.ChkVisible, tip);
                this.AddItem(item);
            }
            catch { item?.Dispose(); }
        }
    }
}
