using ContextMenuX.Controls;
using ContextMenuX.Methods;
using System;
using System.Windows.Forms;

namespace ContextMenuX.Controls.Interfaces
{
    interface ITsiShortcutCommandItem
    {
        ShellLink ShellLink { get; }
        ShortcutCommandMenuItem TsiChangeCommand { get; set; }
        ContextMenuStrip ContextMenuStrip { get; set; }
    }

    sealed class ShortcutCommandMenuItem : ToolStripMenuItem
    {
        readonly ITsiShortcutCommandItem owner;
        public ShortcutCommandMenuItem(ITsiShortcutCommandItem item) : base(AppString.Menu.ChangeCommand)
        {
            owner = item;
            item.ContextMenuStrip.Opening += (sender, e) =>
            {
                this.Visible = !string.IsNullOrEmpty(item.ShellLink?.TargetPath);
            };
        }

        public bool ChangeCommand(ShellLink shellLink)
        {
            using(CommandEditorDialog dlg = new CommandEditorDialog("快捷方式", true))
            {
                dlg.Command = CommandTemplate.Compose(shellLink.TargetPath, shellLink.Arguments);
                dlg.WorkingDirectory = shellLink.WorkingDirectory;
                if(dlg.ShowDialog() != DialogResult.OK) return false;
                if(!CommandTemplate.TrySplit(dlg.Command, out string program, out string arguments))
                {
                    AppMessageBox.Show("无法拆分程序路径与参数，请检查程序路径引号。");
                    return false;
                }
                string previousTarget = shellLink.TargetPath;
                string previousArguments = shellLink.Arguments;
                string previousDirectory = shellLink.WorkingDirectory;
                try
                {
                    GuardedFiles.Run("Shortcut.Command", new[] { shellLink.ShortcutPath }, () =>
                    {
                        shellLink.TargetPath = Environment.ExpandEnvironmentVariables(program);
                        shellLink.Arguments = arguments;
                        shellLink.WorkingDirectory = Environment.ExpandEnvironmentVariables(dlg.WorkingDirectory);
                        shellLink.Save();
                        if(owner is WinXItem) { WinXHasher.HashLnk(shellLink.ShortcutPath); shellLink.Load(); }
                    });
                    return true;
                }
                catch(Exception exception)
                {
                    try
                    {
                        shellLink.TargetPath = previousTarget;
                        shellLink.Arguments = previousArguments;
                        shellLink.WorkingDirectory = previousDirectory;
                    }
                    catch(Exception restoreError) { System.Diagnostics.Trace.WriteLine(restoreError); }
                    AppMessageBox.Show("快捷方式保存未完成，请刷新后核对文件。\r\n" + exception.Message);
                    return false;
                }
            }
        }

    }
}
