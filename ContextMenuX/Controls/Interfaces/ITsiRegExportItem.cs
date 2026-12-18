using ContextMenuX.Methods;
using System;
using System.IO;
using System.Windows.Forms;

namespace ContextMenuX.Controls.Interfaces
{
    interface ITsiRegExportItem
    {
        string Text { get; set; }
        string RegPath { get; }
        ContextMenuStrip ContextMenuStrip { get; set; }
        RegExportMenuItem TsiRegExport { get; set; }
    }

    sealed class RegExportMenuItem : ToolStripMenuItem
    {
        public RegExportMenuItem(ITsiRegExportItem item) : base(AppString.Menu.ExportRegistry)
        {
            item.ContextMenuStrip.Opening += (sender, e) =>
            {
                if(string.IsNullOrEmpty(item.RegPath)) { this.Visible = false; return; }
                using(var key = RegistryEx.GetRegistryKey(item.RegPath))
                    this.Visible = key != null;
            };
            this.Click += (sender, e) =>
            {
                using(SaveFileDialog dlg = new SaveFileDialog())
                {
                    string date = DateTime.Today.ToString("yyyy-MM-dd");
                    string time = DateTime.Now.ToString("HH.mm.ss");
                    string dirPath = Path.Combine(AppConfig.BackupDir, date);
                    try
                    {
                        FileOperations.CheckSafePath(dirPath);
                        bool existed = Directory.Exists(dirPath);
                        Directory.CreateDirectory(dirPath);
                        dlg.FileName = $"{ObjectPath.RemoveIllegalChars(item.Text ?? "")} - {time}.reg";
                        dlg.InitialDirectory = dirPath;
                        dlg.Filter = $"{AppString.Dialog.RegistryFile}|*.reg";
                        if(dlg.ShowDialog() == DialogResult.OK) ExternalProgram.ExportRegistry(item.RegPath, dlg.FileName);
                        if(!existed && Directory.GetFileSystemEntries(dirPath).Length == 0) Directory.Delete(dirPath);
                    }
                    catch(Exception exception) { AppMessageBox.Show("导出未完成。\r\n" + exception.Message); }
                }
            };
        }
    }
}
