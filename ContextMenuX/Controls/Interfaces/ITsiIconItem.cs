using ContextMenuX.Controls;
using ContextMenuX.Methods;
using System.Drawing;
using System.Windows.Forms;

namespace ContextMenuX.Controls.Interfaces
{
    interface ITsiIconItem
    {
        ChangeIconMenuItem TsiChangeIcon { get; set; }
        string IconLocation { get; set; }
        string IconPath { get; set; }
        int IconIndex { get; set; }
        Icon ItemIcon { get; }
    }

    sealed class ChangeIconMenuItem : ToolStripMenuItem
    {
        public ChangeIconMenuItem(ITsiIconItem item) : base(AppString.Menu.ChangeIcon)
        {
            this.Click += (sender, e) =>
            {
                using(IconDialog dlg = new IconDialog())
                {
                    dlg.IconPath = item.IconPath;
                    dlg.IconIndex = item.IconIndex;
                    if(dlg.ShowDialog() != DialogResult.OK) return;
                    using(Icon icon = ResourceIcon.GetIcon(dlg.IconPath, dlg.IconIndex))
                    {
                        Image image = icon?.ToBitmap();
                        if(image == null) return;
                        item.IconPath = dlg.IconPath;
                        item.IconIndex = dlg.IconIndex;
                        try
                        {
                            item.IconLocation = $"{dlg.IconPath},{dlg.IconIndex}";
                            ((MyListItem)item).SetOwnedImage(image);
                        }
                        catch(System.Exception error) { image.Dispose(); AppMessageBox.Show("图标保存未完成，请刷新核对。\r\n" + error.Message); }
                    }
                }
            };
        }
    }
}
