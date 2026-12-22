using ContextMenuX.Methods;
using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace ContextMenuX.Controls
{
    sealed class ShellExecuteDialog : CommonDialog
    {
        public string Verb { get; set; }
        public int WindowStyle { get; set; }
        public override void Reset() { }

        protected override bool RunDialog(IntPtr hwndOwner)
        {
            using(ShellExecuteForm frm = new ShellExecuteForm())
            {
                frm.TopMost = AppConfig.TopMost;
                bool flag = frm.ShowDialog() == DialogResult.OK;
                if(flag)
                {
                    this.Verb = frm.Verb;
                    this.WindowStyle = frm.WindowStyle;
                }
                return flag;
            }
        }

        public static string GetCommand(string fileName, string arguments, string verb, int windowStyle, string directory = null)
        {
            fileName = CommandTemplate.RequireTarget(fileName, arguments);
            if(CommandTemplate.ContainsLineBreakOrNull(verb) || CommandTemplate.ContainsLineBreakOrNull(directory))
                throw new InvalidDataException("ShellExecute 操作和工作目录不能包含换行或空字符。");
            if(windowStyle < 0 || windowStyle > 10) throw new InvalidDataException("ShellExecute 窗口样式必须在 0 到 10 之间。");
            // Keep variable paths for the launcher. An omitted directory stays unspecified.
            if(!fileName.Contains('%') && ObjectPath.GetFullFilePath(fileName, out string filePath))
                fileName = filePath;
            var command = new ShellCommand(fileName, arguments ?? "", verb ?? "", windowStyle, directory ?? "");
            return CommandTemplate.Compose(Path.Combine(Application.StartupPath, ShellCommand.LauncherFileName), command.Encode());
        }

        sealed class ShellExecuteForm : Form
        {
            private const string ApiInfoUrl = "https://docs.microsoft.com/windows/win32/api/shellapi/nf-shellapi-shellexecutea";
            private static readonly string[] Verbs = new[] { "open", "runas", "edit", "print", "find", "explore" };
            public ShellExecuteForm()
            {
                this.SuspendLayout();
                this.HelpButton = true;
                this.Text = "ShellExecute";
                this.AcceptButton = btnOK;
                this.CancelButton = btnCancel;
                this.Font = SystemFonts.MenuFont;
                this.FormBorderStyle = FormBorderStyle.FixedSingle;
                this.StartPosition = FormStartPosition.CenterParent;
                this.ShowIcon = ShowInTaskbar = MaximizeBox = MinimizeBox = false;
                this.HelpButtonClicked += (sender, e) => ExternalProgram.OpenWebUrl(ApiInfoUrl);
                this.InitializeComponents();
                this.ResumeLayout();
            }
            public string Verb { get; set; }
            public int WindowStyle { get; set; }

            readonly RadioButton[] rdoVerbs = new RadioButton[6];
            readonly GroupBox grpVerb = new GroupBox { Text = "Verb" };
            readonly Label lblStyle = new Label
            {
                Text = "WindowStyle",
                AutoSize = true
            };
            readonly NumericUpDown nudStyle = new NumericUpDown
            {
                TextAlign = HorizontalAlignment.Center,
                Width = 80.DpiZoom(),
                Maximum = 10,
                Minimum = 0,
                Value = 1
            };
            readonly Button btnOK = new Button
            {
                Text = ResourceString.OK,
                DialogResult = DialogResult.OK,
                AutoSize = true
            };
            readonly Button btnCancel = new Button
            {
                Text = ResourceString.Cancel,
                DialogResult = DialogResult.Cancel,
                AutoSize = true
            };

            private void InitializeComponents()
            {
                this.Controls.AddRange(new Control[] { grpVerb, lblStyle, nudStyle, btnOK, btnCancel });
                int a = 10.DpiZoom();
                int b = 2 * a;
                for(int i = 0; i < 6; i++)
                {
                    rdoVerbs[i] = new RadioButton
                    {
                        Text = Verbs[i],
                        AutoSize = true,
                        Parent = grpVerb,
                        Location = new Point(a, b + a)
                    };
                    if(i > 0) rdoVerbs[i].Left += rdoVerbs[i - 1].Right;
                }
                rdoVerbs[0].Checked = true;
                grpVerb.Width = rdoVerbs[5].Right + a;
                grpVerb.Height = rdoVerbs[5].Bottom + b;
                lblStyle.Left = grpVerb.Left = grpVerb.Top = b;
                btnOK.Top = btnCancel.Top = lblStyle.Top = nudStyle.Top = grpVerb.Bottom + b;
                nudStyle.Left = lblStyle.Right + b;
                btnCancel.Left = grpVerb.Right - btnCancel.Width;
                btnOK.Left = btnCancel.Left - btnOK.Width - b;
                this.ClientSize = new Size(btnCancel.Right + b, btnCancel.Bottom + b);
                btnOK.Click += (sender, e) =>
                {
                    for(int i = 0; i < 6; i++)
                    {
                        if(rdoVerbs[i].Checked)
                        {
                            this.Verb = rdoVerbs[i].Text;
                            break;
                        }
                    }
                    this.WindowStyle = (int)nudStyle.Value;
                };
            }
        }
    }

    sealed class ShellExecuteCheckBox : CheckBox
    {
        public ShellExecuteCheckBox()
        {
            this.Text = "ShellExecute";
            this.AutoSize = true;
            //this.Font = SystemFonts.DialogFont;
            //this.Font = new Font(this.Font.FontFamily, this.Font.Size - 1F);
        }

        public string Verb { get; set; }
        public int WindowStyle { get; set; }

        readonly ToolTip ttpInfo = new ToolTip { InitialDelay = 1 };

        protected override void OnClick(EventArgs e)
        {
            if(this.Checked)
            {
                this.Checked = false;
                ttpInfo.RemoveAll();
            }
            else
            {
                using(ShellExecuteDialog dlg = new ShellExecuteDialog())
                {
                    if(dlg.ShowDialog() != DialogResult.OK) return;
                    this.Verb = dlg.Verb;
                    this.WindowStyle = dlg.WindowStyle;
                    this.Checked = true;
                    ttpInfo.SetToolTip(this, $"Verb: \"{Verb}\"\nWindowStyle: {WindowStyle}");
                }
            }
        }
    }
}
