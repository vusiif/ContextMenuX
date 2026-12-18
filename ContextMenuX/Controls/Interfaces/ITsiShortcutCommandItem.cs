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

        internal static byte[] Hash(string path)
        {
            FileOperations.CheckSafePath(path);
            using var stream = System.IO.File.OpenRead(path);
            return System.Security.Cryptography.SHA256.HashData(stream);
        }

        public bool ChangeCommand(ShellLink shellLink)
        {
            using(CommandEditorDialog dlg = new CommandEditorDialog("快捷方式", true))
            {
                string previousTarget, previousArguments, previousDirectory;
                byte[] before;
                try
                {
                    before = Hash(shellLink.ShortcutPath);
                    shellLink.Load();
                    previousTarget = shellLink.RawTargetPath;
                    if(string.IsNullOrEmpty(previousTarget)) previousTarget = shellLink.TargetPath;
                    previousArguments = shellLink.Arguments;
                    previousDirectory = shellLink.WorkingDirectory;
                }
                catch(Exception error) { AppMessageBox.Show(error.Message); return false; }
                dlg.Command = CommandTemplate.Compose(previousTarget, previousArguments);
                dlg.WorkingDirectory = previousDirectory;
                if(dlg.ShowDialog() != DialogResult.OK) return false;
                if(!CommandTemplate.TrySplit(dlg.Command, out string program, out string arguments))
                {
                    AppMessageBox.Show("无法拆分程序路径与参数，请检查程序路径引号。");
                    return false;
                }
                try
                {
                    GuardedFiles.Run("Shortcut.Command", new[] { shellLink.ShortcutPath }, () =>
                    {
                        if(!before.AsSpan().SequenceEqual(Hash(shellLink.ShortcutPath)))
                            throw new System.IO.IOException("编辑期间快捷方式已变化，未覆盖。");
                        if(program != previousTarget) shellLink.TargetPath = program;
                        shellLink.Arguments = arguments;
                        if(dlg.WorkingDirectory != previousDirectory) shellLink.WorkingDirectory = dlg.WorkingDirectory;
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
