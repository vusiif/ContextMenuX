using ContextMenuX.Controls;
using ContextMenuX.Methods;
using System;
using System.Windows.Forms;

namespace ContextMenuX.Controls.Interfaces
{
    interface ITsiTextItem
    {
        string Text { get; set; }
        string ItemText { get; set; }
        Action<string> BeginTextEdit(out string initial)
        {
            initial = Text;
            return value => ItemText = value;
        }
        ChangeTextMenuItem TsiChangeText { get; set; }
    }

    sealed class ChangeTextMenuItem : ToolStripMenuItem
    {
        public ChangeTextMenuItem(ITsiTextItem item) : base(AppString.Menu.ChangeText)
        {
            this.Click += (sender, e) =>
            {
                try
                {
                    var save = item.BeginTextEdit(out string initial);
                    string name = ChangeText(initial);
                    if(name != null && name != initial) save(name);
                }
                catch(Exception exception) { AppMessageBox.Show("修改未完成。\r\n" + exception.Message); }
            };
        }

        private string ChangeText(string text)
        {
            using(InputDialog dlg = new InputDialog { Text = text, Title = AppString.Menu.ChangeText })
            {
                if(dlg.ShowDialog() != DialogResult.OK) return null;
                if(dlg.Text.Length == 0)
                {
                    AppMessageBox.Show(AppString.Message.TextCannotBeEmpty);
                    return ChangeText(text);
                }
                else if(ResourceString.GetDirectString(dlg.Text).Length == 0)
                {
                    AppMessageBox.Show(AppString.Message.StringParsingFailed);
                    return ChangeText(text);
                }
                else return dlg.Text;
            }
        }
    }
}
