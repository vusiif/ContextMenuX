using ContextMenuX.Methods;
using System;
using System.IO;
using System.Windows.Forms;

namespace ContextMenuX.Controls
{
    sealed class NewShellDialog : CommonDialog
    {
        public string ShellPath { get; set; }//传入的Shell注册表路径
        public string ScenePath { get; set; }//菜单项所处环境注册表路径
        public string NewItemRegPath { get; private set; }//返回的新ShellItem的注册表路径
        public string NewItemKeyName => RegistryEx.GetKeyName(NewItemRegPath);

        public override void Reset() { }

        protected override bool RunDialog(IntPtr hwndOwner)
        {
            using(NewShellForm frm = new NewShellForm
            {
                ScenePath = this.ScenePath,
                ShellPath = this.ShellPath
            })
            {
                frm.TopMost = AppConfig.TopMost;
                bool flag = frm.ShowDialog() == DialogResult.OK;
                if(flag) this.NewItemRegPath = frm.NewItemRegPath;
                return flag;
            }
        }

        sealed class NewShellForm : NewItemForm
        {
            public string ShellPath { get; set; }
            public string NewItemRegPath { get; private set; }//返回的新建菜单项注册表路径
            public string ScenePath { get; set; }//菜单所处环境路径，用于判断添加后缀

            readonly RadioButton rdoSingle = new RadioButton
            {
                Text = AppString.Dialog.SingleMenu,
                AutoSize = true,
                Checked = true
            };
            readonly RadioButton rdoMulti = new RadioButton
            {
                Text = AppString.Dialog.MultiMenu,
                AutoSize = true
            };
            readonly ShellExecuteCheckBox chkSE = new ShellExecuteCheckBox();
            readonly Button btnPreview = new Button { Text = "校验 / 编辑完整命令…", AutoSize = true };
            readonly Label lblCreationScope = new Label { AutoSize = true };

            static readonly string[] DirScenePaths = {
                ShellList.MENUPATH_DIRECTORY,
                ShellList.MENUPATH_BACKGROUND,
                $@"{ShellList.SYSFILEASSPATH}\Directory."
            };
            static readonly string[] FileObjectsScenePaths = {
                ShellList.MENUPATH_FILE,
                ShellList.MENUPATH_FOLDER,
                ShellList.MENUPATH_ALLOBJECTS,
                ShellList.SYSFILEASSPATH,
                ShellList.MENUPATH_UNKNOWN,
                ShellList.MENUPATH_UWPLNK
            };

            protected override void InitializeComponents()
            {
                base.InitializeComponents();
                this.Controls.AddRange(new Control[] { rdoSingle, rdoMulti, chkSE });
                rdoSingle.Top = rdoMulti.Top = chkSE.Top = btnOK.Top + (btnOK.Height - rdoSingle.Height) / 2;
                rdoSingle.Left = lblCommand.Left;
                rdoMulti.Left = rdoSingle.Right + 20.DpiZoom();
                chkSE.Left = rdoMulti.Right + 20.DpiZoom();
                btnPreview.Left = lblCommand.Left;
                btnPreview.Top = btnOK.Bottom + 16.DpiZoom();
                Controls.Add(btnPreview);
                lblCreationScope.Left = lblCommand.Left;
                lblCreationScope.Top = btnPreview.Bottom + 10.DpiZoom();
                lblCreationScope.MaximumSize = new System.Drawing.Size(ClientSize.Width - 40.DpiZoom(), 0);
                Controls.Add(lblCreationScope);
                lblCreationScope.Text = "创建前保存计划；HKCR 新项目写入当前用户 HKCU\\Software\\Classes。";
                ClientSize = new System.Drawing.Size(ClientSize.Width, lblCreationScope.Bottom + 20.DpiZoom());
                MinimumSize = Size;
                btnPreview.Click += (sender, e) =>
                {
                    string command;
                    try { command = chkSE.Checked ? BuildCommand() : ItemCommand; }
                    catch(InvalidDataException exception) { AppMessageBox.Show(exception.Message); return; }
                    using(var editor = new CommandEditorDialog(ScenePath))
                    {
                        editor.Command = command;
                        editor.ReadOnlyTemplate = chkSE.Checked;
                        if(editor.ShowDialog(this) != DialogResult.OK) return;
                        if(chkSE.Checked) return;
                        if(!CommandTemplate.TrySplit(editor.Command, out string program, out string arguments))
                        {
                            AppMessageBox.Show("无法拆分程序路径与参数，请检查程序路径引号。");
                            return;
                        }
                        ItemFilePath = program;
                        Arguments = arguments;
                    }
                };

                rdoMulti.CheckedChanged += (sender, e) =>
                {
                    if(rdoMulti.Checked)
                    {
                        chkSE.Checked = false;
                        if(WinOsVersion.Current == WinOsVersion.Vista)
                        {
                            AppMessageBox.Show(AppString.Message.VistaUnsupportedMulti);
                            rdoSingle.Checked = true;
                            return;
                        }
                    }
                    lblCommand.Enabled = txtFilePath.Enabled = lblArguments.Enabled
                    = txtArguments.Enabled = btnBrowse.Enabled = chkSE.Enabled = !rdoMulti.Checked;
                    btnPreview.Enabled = !rdoMulti.Checked;
                };

                btnBrowse.Click += (sender, e) => BrowseFile();

                btnOK.Click += (sender, e) =>
                {
                    string text = ItemText;
                    if(text.IsNullOrWhiteSpace())
                    {
                        AppMessageBox.Show(AppString.Message.TextCannotBeEmpty);
                        return;
                    }
                    try
                    {
                        bool submenu = rdoMulti.Checked;
                        string command = submenu ? null : BuildCommand();
                        if(command != null)
                        {
                            string[] issues = CommandEditorDialog.InspectCommand(command, null, out _, out _);
                            if(issues.Length > 0 && AppMessageBox.Show(string.Join("\n", issues) + "\n\n仍然创建此菜单？", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                        }
                        AddNewItem(text, command, submenu);
                        DialogResult = DialogResult.OK;
                    }
                    catch(Exception exception) { AppMessageBox.Show(exception.Message); }
                };
            }

            private void BrowseFile()
            {
                using(OpenFileDialog dlg = new OpenFileDialog())
                {
                    dlg.DereferenceLinks = false;
                    dlg.Filter = $"{AppString.Dialog.Program}|*.exe|{AppString.Dialog.AllFiles}|*";
                    if(dlg.ShowDialog() != DialogResult.OK) return;
                    string filePath = dlg.FileName;
                    string arguments = "";
                    ItemText = Path.GetFileNameWithoutExtension(filePath);
                    string extension = Path.GetExtension(filePath).ToLower();
                    if(extension == ".lnk")
                    {
                        using(ShellLink shellLink = new ShellLink(filePath))
                        {
                            filePath = shellLink.TargetPath;
                            arguments = shellLink.Arguments;
                            extension = Path.GetExtension(filePath);
                        }
                    }
                    string exePath = FileExtension.GetExtentionInfo(FileExtension.AssocStr.Executable, extension);
                    if(File.Exists(exePath))
                    {
                        ItemFilePath = exePath;
                        Arguments = "\"" + filePath + "\"";
                        if(!arguments.IsNullOrWhiteSpace()) Arguments += " " + arguments;
                    }
                    else
                    {
                        ItemFilePath = filePath;
                        Arguments = arguments;
                    }
                    if(Array.FindIndex(DirScenePaths, path
                       => ScenePath.StartsWith(path, StringComparison.OrdinalIgnoreCase)) != -1)
                    {
                        if(ScenePath != ShellList.MENUPATH_BACKGROUND)
                        {
                            if(!Arguments.IsNullOrWhiteSpace()) Arguments += " ";
                            Arguments += "\"%V\"";//自动加目录后缀
                        }
                    }
                    else if(Array.FindIndex(FileObjectsScenePaths, path
                       => ScenePath.StartsWith(path, StringComparison.OrdinalIgnoreCase)) != -1)
                    {
                        if(!Arguments.IsNullOrWhiteSpace()) Arguments += " ";
                        Arguments += "\"%1\"";//自动加文件对象后缀
                    }
                }
            }

            private string BuildCommand() => chkSE.Checked
                ? ShellExecuteDialog.GetCommand(ItemFilePath, Arguments, chkSE.Verb, chkSE.WindowStyle)
                : CommandTemplate.Compose(CommandTemplate.RequireTarget(ItemFilePath, Arguments), Arguments);

            private void AddNewItem(string text, string command, bool submenu)
            {
                string path = ObjectPath.GetNewPathWithIndex($@"{ShellPath}\Item", ObjectPath.PathType.Registry, 0);
                RegistryEx.CreateTree(path, RegistryTreeOperations.CreateMenuPlan(text, command, submenu));
                NewItemRegPath = path;
            }
        }
    }
}
