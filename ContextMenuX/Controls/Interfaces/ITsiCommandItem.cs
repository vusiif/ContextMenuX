using ContextMenuX.Controls;
using ContextMenuX.Methods;
using System.Windows.Forms;

namespace ContextMenuX.Controls.Interfaces
{
    interface ITsiCommandItem
    {
        string ItemCommand { get; set; }
        ChangeCommandMenuItem TsiChangeCommand { get; set; }
    }

    sealed class ChangeCommandMenuItem : ToolStripMenuItem
    {
        public bool CommandCanBeEmpty { get; set; }

        public ChangeCommandMenuItem(ITsiCommandItem item) : base(AppString.Menu.ChangeCommand)
        {
            this.Click += (sender, e) =>
            {
                try
                {
                    string command = ChangeCommand(item.ItemCommand, (item as ITsiRegPathItem)?.RegPath);
                    if(command != null) item.ItemCommand = command;
                }
                catch(System.Exception exception) { AppMessageBox.Show(exception.Message); }
            };
        }

        private string ChangeCommand(string command, string context)
        {
            using(CommandEditorDialog dlg = new CommandEditorDialog(context))
            {
                dlg.Command = command;
                dlg.CommandCanBeEmpty = CommandCanBeEmpty;
                if(dlg.ShowDialog() != DialogResult.OK) return null;
                return dlg.Command;
            }
        }
    }
}
