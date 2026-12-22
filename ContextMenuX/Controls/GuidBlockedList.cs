using ContextMenuX.Controls;
using ContextMenuX.Methods;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ContextMenuX.Controls
{
    sealed class GuidBlockedList : MyList
    {
        public const string HKLMBLOCKED = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked";
        public const string HKCUBLOCKED = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked";
        public static readonly string[] BlockedPaths = { HKLMBLOCKED, HKCUBLOCKED };

        public void LoadItems()
        {
            this.AddNewItem();
            this.LoadBlockedItems();
        }

        private void LoadBlockedItems()
        {
            List<string> values = new List<string>();
            foreach(string path in BlockedPaths)
            {
                using(RegistryKey key = RegistryEx.GetRegistryKey(path))
                {
                    if(key == null) continue;
                    foreach(string value in key.GetValueNames())
                    {
                        if(values.Contains(value, StringComparer.OrdinalIgnoreCase)) continue;
                        this.AddItem(new GuidBlockedItem(value));
                        values.Add(value);
                    }
                }
            }
        }

        private void AddNewItem()
        {
            NewItem newItem = new NewItem(AppString.Other.AddGuidBlockedItem);
            this.AddItem(newItem);
            newItem.AddNewItem += () =>
            {
                using(InputDialog dlg = new InputDialog { Title = AppString.Dialog.InputGuid })
                {
                    try
                    {
                        if(GuidEx.TryParse(Clipboard.GetText(), out Guid clipboardGuid)) dlg.Text = clipboardGuid.ToString();
                    }
                    catch(ExternalException error)
                    {
                        AppMessageBox.Show("无法读取剪贴板，请手动输入 GUID。\r\n" + error.Message);
                    }
                    if(dlg.ShowDialog() != DialogResult.OK) return;
                    if(GuidEx.TryParse(dlg.Text, out Guid guid))
                    {
                        string value = guid.ToString("B");
                        for(int i = 1; i < Controls.Count; i++)
                        {
                            if(((GuidBlockedItem)Controls[i]).Guid.Equals(guid))
                            {
                                AppMessageBox.Show(AppString.Message.HasBeenAdded);
                                return;
                            }
                        }
                        try { RegistryEx.SetExtensionBlocked(BlockedPaths, value, true); }
                        catch(Exception error) { AppMessageBox.Show(error.Message); return; }
                        this.InsertItem(new GuidBlockedItem(value), 1);
                        ExplorerRestarter.Show();
                    }
                    else AppMessageBox.Show(AppString.Message.MalformedGuid);
                }
            };
        }
    }
}
