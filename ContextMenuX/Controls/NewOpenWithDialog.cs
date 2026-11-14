using ContextMenuX.Methods;
using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

namespace ContextMenuX.Controls
{
    sealed class NewOpenWithDialog : CommonDialog
    {
        public string RegPath { get; private set; }
        public override void Reset() { }

        internal static string CreateRegistration(string appPath, string text, string command)
        {
            RegistryEx.CreateTree(appPath, RegistryTreeOperations.CreateOpenWithPlan(text, command));
            return appPath + @"\shell\open\command";
        }

        protected override bool RunDialog(IntPtr hwndOwner)
        {
            using(NewOpenWithForm frm = new NewOpenWithForm())
            {
                frm.TopMost = AppConfig.TopMost;
                bool flag = frm.ShowDialog() == DialogResult.OK;
                if(flag) this.RegPath = frm.RegPath;
                return flag;
            }
        }

        sealed class NewOpenWithForm : NewItemForm
        {
            public string RegPath { get; private set; }

            private string FilePath;
            private string FileName => Path.GetFileName(FilePath);
            private string AppRegPath => $@"{RegistryEx.CLASSES_ROOT}\Applications\{FileName}";
            private string CommandPath => $@"{AppRegPath}\shell\open\command";

            protected override void InitializeComponents()
            {
                base.InitializeComponents();
                var scope = new Label { AutoSize = true, Left = lblCommand.Left, Top = btnOK.Bottom + 12.DpiZoom(),
                    MaximumSize = new System.Drawing.Size(ClientSize.Width - 40.DpiZoom(), 0),
                    Text = "新项目写入当前用户 Classes；已有同名应用项不覆盖。可从操作历史撤销。" };
                Controls.Add(scope);
                ClientSize = new System.Drawing.Size(ClientSize.Width, scope.Bottom + 20.DpiZoom());
                MinimumSize = Size;
                btnBrowse.Click += (sender, e) => BrowseFile();
                btnOK.Click += (sender, e) =>
                {
                    if(string.IsNullOrEmpty(ItemText))
                    {
                        AppMessageBox.Show(AppString.Message.TextCannotBeEmpty);
                        return;
                    }
                    if(ItemCommand.IsNullOrWhiteSpace())
                    {
                        AppMessageBox.Show(AppString.Message.CommandCannotBeEmpty);
                        return;
                    }
                    FilePath = ObjectPath.ExtractFilePath(base.ItemFilePath);
                    using(var key = RegistryEx.GetRegistryKey(CommandPath))
                    {
                        string path = ObjectPath.ExtractFilePath(key?.GetValue("")?.ToString());
                        string name = Path.GetFileName(path);
                        if(FilePath != null && FilePath.Equals(path, StringComparison.OrdinalIgnoreCase))
                        {
                            AppMessageBox.Show(AppString.Message.HasBeenAdded);
                            return;
                        }
                        if(FileName == null || FileName.Equals(name, StringComparison.OrdinalIgnoreCase))
                        {
                            AppMessageBox.Show(AppString.Message.UnsupportedFilename);
                            return;
                        }
                    }
                    try
                    {
                        AddNewItem();
                        this.DialogResult = DialogResult.OK;
                    }
                    catch(Exception error) { AppMessageBox.Show("新建打开方式未完成。\r\n" + error.Message); }
                };
            }

            private void BrowseFile()
            {
                using(OpenFileDialog dlg = new OpenFileDialog())
                {
                    dlg.Filter = $"{AppString.Dialog.Program}|*.exe";
                    if(dlg.ShowDialog() == DialogResult.OK)
                    {
                        base.ItemFilePath = dlg.FileName;
                        Arguments = "\"%1\"";
                        ItemText = FileVersionInfo.GetVersionInfo(dlg.FileName).FileDescription;
                    }
                }
            }

            private void AddNewItem()
            {
                RegPath = CreateRegistration(AppRegPath, ItemText, ItemCommand);
            }
        }
    }
}
