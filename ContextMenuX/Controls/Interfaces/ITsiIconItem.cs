using ContextMenuX.Controls;
using ContextMenuX.Methods;
using System.Drawing;
using System.Windows.Forms;

namespace ContextMenuX.Controls.Interfaces
{
    interface ITsiIconItem
    {
        ChangeIconMenuItem TsiChangeIcon { get; set; }
        string IconLocation { get; }
        System.Action<string, int> BeginIconEdit();
        string IconPath { get; set; }
        int IconIndex { get; set; }
        Icon ItemIcon { get; }
    }

    sealed class ChangeIconMenuItem : ToolStripMenuItem
    {
        internal static System.Action<string, int> EditRegistryIcon(System.Func<string> path, string name, bool requireKey = true)
        {
            var edit = RegistryEx.BeginValueEdit(path(), name, requireKey);
            string raw = edit.Text;
            return (file, index) =>
            {
                if(!string.IsNullOrEmpty(raw))
                {
                    int comma = raw.LastIndexOf(',');
                    string original = comma >= 0 && int.TryParse(raw.Substring(comma + 1), out _) ? raw.Substring(0, comma) : raw;
                    if(string.Equals(System.Environment.ExpandEnvironmentVariables(original.Trim('"')), file, System.StringComparison.OrdinalIgnoreCase))
                        file = original;
                }
                RegistryEx.SaveEdits(edit.TextChange(path(), $"{file},{index}"));
            };
        }

        public ChangeIconMenuItem(ITsiIconItem item) : base(AppString.Menu.ChangeIcon)
        {
            this.Click += (sender, e) =>
            {
                try
                {
                    var save = item.BeginIconEdit();
                    if(save == null) return;
                    using var dlg = new IconDialog { IconPath = item.IconPath, IconIndex = item.IconIndex };
                    if(dlg.ShowDialog() != DialogResult.OK) return;
                    using Icon icon = ResourceIcon.GetIcon(dlg.IconPath, dlg.IconIndex);
                    if(icon == null) return;
                    save(dlg.IconPath, dlg.IconIndex);
                    item.IconPath = dlg.IconPath;
                    item.IconIndex = dlg.IconIndex;
                    ((MyListItem)item).SetOwnedImage(icon.ToBitmap());
                }
                catch(System.Exception error) { AppMessageBox.Show("图标保存未完成，请刷新核对。\r\n" + error.Message); }
            };
        }
    }
}
