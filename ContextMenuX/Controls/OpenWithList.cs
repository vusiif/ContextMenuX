using ContextMenuX.Controls;
using ContextMenuX.Methods;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace ContextMenuX.Controls
{
    sealed class OpenWithList : MyList
    {
        internal IEnumerable<object> LoadSteps()
        {
            foreach(var step in LoadOpenWithItems()) yield return step;
            this.SortItemByText();
            this.AddNewItem();
            VisibleRegRuleItem storeItem = new VisibleRegRuleItem(VisibleRegRuleItem.UseStoreOpenWith)
            {
                //Win8及以上版本系统才有在应用商店中查找应用
                Visible = WinOsVersion.Current >= WinOsVersion.Win8
            };
            this.InsertItem(storeItem, 1);
        }

        private IEnumerable<object> LoadOpenWithItems()
        {
            using(RegistryKey root = RegistryKey.OpenBaseKey(RegistryHive.ClassesRoot, RegistryView.Default))
            using(RegistryKey appKey = root.OpenSubKey("Applications"))
            {
                if(appKey == null) yield break;
                foreach(string appName in appKey.GetSubKeyNames())
                {
                    yield return null;
                    if(!appName.Contains('.')) continue;//需要为有扩展名的文件名
                    using(RegistryKey shellKey = appKey.OpenSubKey($@"{appName}\shell"))
                    {
                        if(shellKey == null) continue;

                        List<string> names = shellKey.GetSubKeyNames().ToList();
                        if(names.RemoveAll(name => name.Equals("open", StringComparison.OrdinalIgnoreCase)) > 0)
                            names.Insert(0, "open");

                        string keyName = names.Find(name =>
                        {
                            using(RegistryKey cmdKey = shellKey.OpenSubKey(name))
                                return cmdKey != null && cmdKey.GetValue("NeverDefault") == null;
                        });
                        if(keyName == null) continue;

                        using(RegistryKey commandKey = shellKey.OpenSubKey($@"{keyName}\command"))
                        {
                            string command = commandKey?.GetValue("")?.ToString();
                            string filePath = ObjectPath.ExtractFilePath(command);
                            if(filePath != null) this.AddItem(new OpenWithItem(commandKey.Name, filePath));
                        }
                    }
                }
            }
        }

        private void AddNewItem()
        {
            NewItem newItem = new NewItem();
            this.InsertItem(newItem, 0);
            newItem.AddNewItem += () =>
            {
                using(NewOpenWithDialog dlg = new NewOpenWithDialog())
                {
                    if(dlg.ShowDialog() == DialogResult.OK)
                        this.InsertItem(new OpenWithItem(dlg.RegPath), 2);
                }
            };
        }
    }
}
