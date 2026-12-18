using ContextMenuX.Controls;
using ContextMenuX.Methods;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ContextMenuX.Controls
{
    abstract class SwitchDicList : MyList
    {
        public bool UseUserDic { get; set; }

        public void LoadItems()
        {
            foreach(var step in LoadSteps()) { }
        }

        internal abstract IEnumerable<object> LoadSteps();

        public void AddSwitchItem()
        {
            SwitchDicItem item = new SwitchDicItem { UseUserDic = this.UseUserDic };
            item.UseDicChanged += () =>
            {
                this.UseUserDic = item.UseUserDic;
                if(!IsHandleCreated || IsDisposed) return;
                BeginInvoke((Action)(() =>
                {
                    if(IsDisposed || Disposing || item.IsDisposed || item.Parent != this || !Visible) return;
                    if(FindForm() is MainForm form) form.ReloadCurrentPage();
                    else
                    {
                        ClearItems();
                        LoadItems();
                    }
                }));
            };
            this.AddItem(item);
        }
    }

    sealed class SwitchDicItem : MyListItem
    {
        public SwitchDicItem()
        {
            this.Text = AppString.Other.SwitchDictionaries;
            this.AddCtr(cmbDic);
            cmbDic.AutosizeDropDownWidth();
            var font = new Font(this.Font.FontFamily, this.Font.Size + 1F);
            cmbDic.Font = font;
            cmbDic.Disposed += (_, _) => font.Dispose();
            cmbDic.Items.AddRange(new[] { AppString.Other.WebDictionaries, AppString.Other.UserDictionaries });
            cmbDic.SelectionChangeCommitted += (sender, e) =>
            {
                this.Focus();
                if(cmbDic.SelectedIndex == 1 && AppMessageBox.Show(
                    "本地规则可以定义菜单命令、脚本、注册表和 INI 修改。请确认你信任以下目录中的文件：\r\n" + AppConfig.UserDicsDir +
                    "\r\n是否加载本地规则？", MessageBoxButtons.YesNo) != DialogResult.Yes)
                {
                    cmbDic.SelectedIndex = UseUserDic ? 1 : 0;
                    return;
                }
                this.UseUserDic = cmbDic.SelectedIndex == 1;
            };
        }

        private bool? useUserDic = null;
        public bool UseUserDic
        {
            get => useUserDic == true;
            set
            {
                if(useUserDic == value) return;
                bool flag = useUserDic == null;
                useUserDic = value;
                this.Image = this.UseUserDic ? AppImage.User : AppImage.Web;
                cmbDic.SelectedIndex = value ? 1 : 0;
                if(!flag) UseDicChanged?.Invoke();
            }
        }

        public Action UseDicChanged;

        readonly ComboBox cmbDic = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 120.DpiZoom()
        };
    }
}
