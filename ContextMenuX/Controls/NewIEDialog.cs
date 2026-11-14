using ContextMenuX.Methods;
using System;
using System.IO;
using System.Windows.Forms;

namespace ContextMenuX.Controls
{
    sealed class NewIEDialog : CommonDialog
    {
        public string RegPath { get; private set; }
        public override void Reset() { }

        internal static string CreateRegistration(string iePath, string text, string script)
        {
            RegistryEx.CreateIEMenu(iePath, text, script);
            return iePath + @"\MenuExt\" + text;
        }

        protected override bool RunDialog(IntPtr hwndOwner)
        {
            using(NewIEForm frm = new NewIEForm())
            {
                frm.TopMost = AppConfig.TopMost;
                bool flag = frm.ShowDialog() == DialogResult.OK;
                if(flag) this.RegPath = frm.RegPath;
                return flag;
            }
        }

        sealed class NewIEForm : NewItemForm
        {
            public string RegPath { get; set; }
            // MenuExt stores a script path/URL, not a quoted executable command line.
            public override string ItemCommand => Arguments.IsNullOrWhiteSpace() ? ItemFilePath : base.ItemCommand;

            protected override void InitializeComponents()
            {
                base.InitializeComponents();
                var scope = new Label { AutoSize = true, Left = lblCommand.Left, Top = btnOK.Bottom + 12.DpiZoom(),
                    MaximumSize = new System.Drawing.Size(ClientSize.Width - 40.DpiZoom(), 0),
                    Text = "仅管理旧版 IE MenuExt；不适用于 Edge。新建前保存计划，可从操作历史撤销。" };
                Controls.Add(scope);
                ClientSize = new System.Drawing.Size(ClientSize.Width, scope.Bottom + 20.DpiZoom());
                MinimumSize = Size;
                btnOK.Click += (sender, e) =>
                {
                    if(ItemText.IsNullOrWhiteSpace())
                    {
                        AppMessageBox.Show(AppString.Message.TextCannotBeEmpty);
                        return;
                    }
                    if(ItemCommand.IsNullOrWhiteSpace())
                    {
                        AppMessageBox.Show(AppString.Message.CommandCannotBeEmpty);
                        return;
                    }
                    try
                    {
                        AddNewItem();
                        DialogResult = DialogResult.OK;
                    }
                    catch(Exception error) { AppMessageBox.Show("新建 IE 菜单未完成。\r\n" + error.Message); }
                };

                btnBrowse.Click += (sender, e) =>
                {
                    using(OpenFileDialog dlg = new OpenFileDialog())
                    {
                        if(dlg.ShowDialog() != DialogResult.OK) return;
                        this.ItemFilePath = dlg.FileName;
                        this.ItemText = Path.GetFileNameWithoutExtension(dlg.FileName);
                    }
                };
            }

            private void AddNewItem()
            {
                this.RegPath = CreateRegistration(IEList.IEPath, ItemText, ItemCommand);
            }
        }
    }
}
