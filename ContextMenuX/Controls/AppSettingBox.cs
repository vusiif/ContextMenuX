using ContextMenuX.Controls;
using ContextMenuX.Methods;
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace ContextMenuX.Controls
{
    sealed class AppSettingBox : MyList
    {
        public AppSettingBox()
        {
            this.SuspendLayout();
            this.Font = SystemFonts.MenuFont;
            var pageFont = new Font(this.Font.FontFamily, this.Font.Size + 1F);
            this.Font = pageFont;
            Disposed += (_, _) => pageFont.Dispose();
            mliConfigDir.AddCtrs(new Control[] { cmbConfigDir, btnConfigDir });
            mliBackup.AddCtrs(new Control[] { chkBackup, btnHistory, btnBackupDir });
            mliUpdate.AddCtrs(new Control[] { cmbUpdate, btnUpdate });
            mliRepo.AddCtr(cmbRepo);
            mliTopMost.AddCtr(chkTopMost);
            mliProtect.AddCtr(chkProtect);
            mliEngine.AddCtr(cmbEngine);
            mliWinXSortable.AddCtr(chkWinXSortable);
            mliShowFilePath.AddCtr(chkShowFilePath);
            mliOpenMoreRegedit.AddCtr(chkOpenMoreRegedit);
            mliOpenMoreExplorer.AddCtr(chkOpenMoreExplorer);
            mliHideDisabledItems.AddCtr(chkHideDisabledItems);
            mliHideSysStoreItems.AddCtr(chkHideSysStoreItems);

            ToolTipBox.SetToolTip(btnUpdate, AppString.Tip.ImmediatelyCheck);
            ToolTipBox.SetToolTip(cmbConfigDir, AppString.Tip.ConfigPath);
            ToolTipBox.SetToolTip(btnConfigDir, AppString.Menu.FileLocation);
            ToolTipBox.SetToolTip(btnBackupDir, AppString.Menu.FileLocation + "\r\n右键：操作历史与数据恢复");
            ToolTipBox.SetToolTip(chkBackup, "此开关控制附加 .reg 导出；已接入保护的树和单值操作始终保留数据快照。");
            var backupMenu = new ContextMenuStrip();
            btnBackupDir.ContextMenuStrip = backupMenu;
            Disposed += (_, _) => backupMenu.Dispose();
            btnBackupDir.ContextMenuStrip.Items.Add("操作历史与数据恢复…", null, (sender, e) =>
            {
                using(var history = new RegistryHistoryDialog(Path.Combine(AppConfig.BackupDir, "RegistryOperations")))
                    history.ShowDialog(this);
            });
            btnBackupDir.ContextMenuStrip.Items.Add("恢复注册表数据快照到新位置…", null, (sender, e) => RestoreRegistryData());
            btnBackupDir.ContextMenuStrip.Items.Add("文件与快捷方式历史 / 恢复…", null, (sender, e) =>
            {
                using(var history = new FileHistoryDialog(Path.Combine(AppConfig.BackupDir, "FileOperations"))) history.ShowDialog(this);
            });
            btnHistory.Click += (sender, e) =>
            {
                btnBackupDir.ContextMenuStrip.Show(btnHistory, new Point(0, btnHistory.Height));
            };

            cmbRepo.Items.AddRange(new[] { "Github", "Gitee" });
            cmbConfigDir.Items.AddRange(new[] { AppString.Other.AppDataDir, AppString.Other.AppDir });
            cmbEngine.Items.AddRange(AppConfig.EngineUrlsDic.Keys.ToArray());
            cmbEngine.Items.Add(AppString.Other.CustomEngine);
            cmbUpdate.Items.AddRange(new[] { AppString.Other.OnceAWeek, AppString.Other.OnceAMonth,
                AppString.Other.OnceASeason, AppString.Other.NeverCheck });

            cmbConfigDir.Width = cmbEngine.Width = cmbUpdate.Width = cmbRepo.Width = 120.DpiZoom();
            cmbConfigDir.DropDownStyle = cmbEngine.DropDownStyle = cmbUpdate.DropDownStyle
                = cmbRepo.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbConfigDir.AutosizeDropDownWidth();
            cmbEngine.AutosizeDropDownWidth();
            cmbUpdate.AutosizeDropDownWidth();
            cmbRepo.AutosizeDropDownWidth();

            btnUpdate.MouseDown += async (sender, e) =>
            {
                btnUpdate.Enabled = false;
                try { await Updater.UpdateAsync(true); }
                finally { if(!btnUpdate.IsDisposed) btnUpdate.Enabled = true; }
            };
            btnConfigDir.MouseDown += (sender, e) => ExternalProgram.OpenDirectory(AppConfig.ConfigDir);
            btnBackupDir.MouseDown += (sender, e) =>
            {
                if(e.Button == MouseButtons.Left) ExternalProgram.OpenDirectory(AppConfig.BackupDir);
            };
            void Bind(MyCheckBox box, Action<bool> save)
            {
                box.CheckChanged += () =>
                {
                    try { save(box.Checked); }
                    catch(Exception error)
                    {
                        box.SetCheckedWithoutNotify(!box.Checked);
                        AppMessageBox.Show("设置保存失败。\r\n" + error.Message);
                    }
                };
            }
            Bind(chkBackup, value => AppConfig.AutoBackup = value);
            Bind(chkProtect, value => AppConfig.ProtectOpenItem = value);
            Bind(chkWinXSortable, value => AppConfig.WinXSortable = value);
            Bind(chkOpenMoreRegedit, value => AppConfig.OpenMoreRegedit = value);
            Bind(chkTopMost, value =>
            {
                AppConfig.TopMost = value;
                if(FindForm() is Form form) form.TopMost = value;
            });
            Bind(chkOpenMoreExplorer, value => AppConfig.OpenMoreExplorer = value);
            Bind(chkHideDisabledItems, value => AppConfig.HideDisabledItems = value);
            Bind(chkHideSysStoreItems, value => AppConfig.HideSysStoreItems = value);
            cmbRepo.SelectionChangeCommitted += (sender, e) =>
                SaveSelection(cmbRepo, () => AppConfig.RequestUseGithub = cmbRepo.SelectedIndex == 0,
                    () => AppConfig.RequestUseGithub ? 0 : 1);
            Bind(chkShowFilePath, value => AppConfig.ShowFilePath = value);
            cmbUpdate.SelectionChangeCommitted += (sender, e) =>
                SaveSelection(cmbUpdate, ChangeUpdateFrequency, GetUpdateSelectIndex);
            cmbConfigDir.SelectionChangeCommitted += (sender, e) => ChangeConfigDir();
            cmbEngine.SelectionChangeCommitted += (sender, e) => ChangeEngineUrl();
            this.ResumeLayout();
        }

        private void RestoreRegistryData()
        {
            try
            {
                using(var file = new OpenFileDialog { Title = "选择注册表数据快照", Filter = "Registry snapshot|*.registry.json" })
                {
                    string backups = Path.Combine(AppConfig.BackupDir, "RegistryOperations");
                    if(Directory.Exists(backups)) file.InitialDirectory = backups;
                    if(file.ShowDialog() != DialogResult.OK) return;
                    using(var target = new InputDialog
                    {
                        Title = "恢复到新的物理注册表位置（不覆盖、不还原权限）",
                        Text = @"HKCU\Software\ContextMenuX\Recovered\" + DateTime.Now.ToString("yyyyMMdd-HHmmss")
                    })
                    {
                        if(target.ShowDialog() != DialogResult.OK) return;
                        if(AppMessageBox.Show("将数据恢复到以下新位置，不覆盖已有项，也不自动还原 Owner/DACL。\r\n"
                            + target.Text + "\r\n是否继续？", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                        RegistryBackupInfo info = RegistryTreeOperations.InspectBackup(file.FileName);
                        RegistryTreeOperations.CheckCopyTarget(info, target.Text);
                        var operations = new RegistryTreeOperations(backups, info.View);
                        if(info.SnapshotKind == "Value") operations.RestoreValueToNewKey(file.FileName, target.Text);
                        else operations.RestoreData(file.FileName, target.Text);
                        AppMessageBox.Show("数据已恢复到新位置，请核对后再安排菜单恢复：\r\n" + target.Text,
                            MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                }
            }
            catch(Exception exception) { AppMessageBox.Show("恢复未完成。\r\n" + exception.Message); }
        }
        readonly MyListItem mliConfigDir = new MyListItem
        {
            Text = AppString.Other.ConfigPath
        };
        readonly ComboBox cmbConfigDir = new ComboBox();
        readonly PictureButton btnConfigDir = new PictureButton(AppImage.Open);

        readonly MyListItem mliRepo = new MyListItem
        {
            Text = AppString.Other.SetRequestRepo
        };
        readonly ComboBox cmbRepo = new ComboBox();

        readonly MyListItem mliBackup = new MyListItem
        {
            Text = AppString.Other.AutoBackup
        };
        readonly MyCheckBox chkBackup = new MyCheckBox();
        readonly Button btnHistory = new Button { Text = "操作历史 / 恢复…", AutoSize = true };
        readonly PictureButton btnBackupDir = new PictureButton(AppImage.Open);

        readonly MyListItem mliUpdate = new MyListItem
        {
            Text = AppString.Other.SetUpdateFrequency
        };
        readonly ComboBox cmbUpdate = new ComboBox();
        readonly PictureButton btnUpdate = new PictureButton(AppImage.CheckUpdate);

        readonly MyListItem mliTopMost = new MyListItem
        {
            Text = AppString.Other.TopMost
        };
        readonly MyCheckBox chkTopMost = new MyCheckBox();

        readonly MyListItem mliProtect = new MyListItem
        {
            Text = AppString.Other.ProtectOpenItem
        };
        readonly MyCheckBox chkProtect = new MyCheckBox();

        readonly MyListItem mliEngine = new MyListItem
        {
            Text = AppString.Other.WebSearchEngine
        };
        readonly ComboBox cmbEngine = new ComboBox();

        readonly MyListItem mliShowFilePath = new MyListItem
        {
            Text = AppString.Other.ShowFilePath
        };
        readonly MyCheckBox chkShowFilePath = new MyCheckBox();

        readonly MyListItem mliOpenMoreRegedit = new MyListItem
        {
            Text = AppString.Other.OpenMoreRegedit
        };
        readonly MyCheckBox chkOpenMoreRegedit = new MyCheckBox();

        readonly MyListItem mliOpenMoreExplorer = new MyListItem
        {
            Text = AppString.Other.OpenMoreExplorer
        };
        readonly MyCheckBox chkOpenMoreExplorer = new MyCheckBox();

        readonly MyListItem mliHideDisabledItems = new MyListItem
        {
            Text = AppString.Other.HideDisabledItems
        };
        readonly MyCheckBox chkHideDisabledItems = new MyCheckBox();

        readonly MyListItem mliWinXSortable = new MyListItem
        {
            Text = AppString.Other.WinXSortable,
            Visible = WinOsVersion.Current >= WinOsVersion.Win8
        };
        readonly MyCheckBox chkWinXSortable = new MyCheckBox();

        readonly MyListItem mliHideSysStoreItems = new MyListItem
        {
            Text = AppString.Other.HideSysStoreItems,
            Visible = WinOsVersion.Current >= WinOsVersion.Win7
        };
        readonly MyCheckBox chkHideSysStoreItems = new MyCheckBox();

        public override void ClearItems()
        {
            this.Controls.Clear();
        }

        public void LoadItems()
        {
            this.AddItems(new[] { mliConfigDir, mliUpdate, mliRepo, mliEngine, mliBackup, mliTopMost, mliProtect, mliShowFilePath,
                mliHideDisabledItems, mliHideSysStoreItems, mliOpenMoreRegedit, mliOpenMoreExplorer, mliWinXSortable });
            foreach(MyListItem item in this.Controls) item.HasImage = false;
            cmbConfigDir.SelectedIndex = AppConfig.SaveToAppDir ? 1 : 0;
            cmbRepo.SelectedIndex = AppConfig.RequestUseGithub ? 0 : 1;
            cmbUpdate.SelectedIndex = GetUpdateSelectIndex();
            cmbEngine.SelectedIndex = GetEngineSelectIndex();
            chkBackup.SetCheckedWithoutNotify(AppConfig.AutoBackup);
            chkTopMost.SetCheckedWithoutNotify(FindForm()?.TopMost ?? AppConfig.TopMost);
            chkProtect.SetCheckedWithoutNotify(AppConfig.ProtectOpenItem);
            chkWinXSortable.SetCheckedWithoutNotify(AppConfig.WinXSortable);
            chkShowFilePath.SetCheckedWithoutNotify(AppConfig.ShowFilePath);
            chkOpenMoreRegedit.SetCheckedWithoutNotify(AppConfig.OpenMoreRegedit);
            chkOpenMoreExplorer.SetCheckedWithoutNotify(AppConfig.OpenMoreExplorer);
            chkHideDisabledItems.SetCheckedWithoutNotify(AppConfig.HideDisabledItems);
            chkHideSysStoreItems.SetCheckedWithoutNotify(AppConfig.HideSysStoreItems);
        }

        private void ChangeConfigDir()
        {
            string newPath = (cmbConfigDir.SelectedIndex == 0) ? AppConfig.AppDataConfigDir : AppConfig.AppConfigDir;
            if(newPath == AppConfig.ConfigDir) return;
            cmbConfigDir.SelectedIndex = AppConfig.SaveToAppDir ? 1 : 0;
            try
            {
                Action migrate = DirectoryEx.PrepareConfigMigration(AppConfig.ConfigDir, newPath,
                    SingleInstance.RestartHelper, out string archive);
                string prompt = $"将配置、脚本和备份复制到：\r\n{newPath}\r\n\r\n校验通过后，原目录将保留为：\r\n{archive}"
                    + "\r\n\r\n引用旧路径的菜单命令不会自动改写。\r\n" + AppString.Message.RestartApp;
                if(AppMessageBox.Show(prompt, MessageBoxButtons.OKCancel) == DialogResult.OK)
                {
                    AppConfig.ConfigMigrationPending = true;
                    try { SingleInstance.Restart(migrate); }
                    finally { AppConfig.ConfigMigrationPending = false; }
                }
            }
            catch(Exception error)
            {
                MessageBox.Show("配置目录切换未完成，请核对以下位置。\r\n" + error.Message,
                    AppString.General.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void ChangeEngineUrl()
        {
            try
            {
                if(cmbEngine.SelectedIndex < cmbEngine.Items.Count - 1)
                {
                    AppConfig.EngineUrl = AppConfig.EngineUrlsDic[cmbEngine.Text];
                }
                else
                {
                    using var dlg = new InputDialog { Text = AppConfig.EngineUrl, Title = AppString.Other.SetCustomEngine };
                    if(dlg.ShowDialog() == DialogResult.OK) AppConfig.EngineUrl = dlg.Text;
                }
            }
            catch(Exception error) { AppMessageBox.Show("搜索引擎设置保存未完成。\r\n" + error.Message); }
            cmbEngine.SelectedIndex = GetEngineSelectIndex();
        }

        private static void SaveSelection(ComboBox combo, Action save, Func<int> read)
        {
            try { save(); }
            catch(Exception error)
            {
                try { combo.SelectedIndex = read(); }
                catch(Exception readError)
                {
                    combo.SelectedIndex = -1;
                    AppMessageBox.Show("设置保存失败，无法读取当前值。\r\n" + error.Message + "\r\n" + readError.Message);
                    return;
                }
                AppMessageBox.Show("设置保存失败。\r\n" + error.Message);
            }
        }

        private void ChangeUpdateFrequency()
        {
            int day = 30;
            switch(cmbUpdate.SelectedIndex)
            {
                case 0:
                    day = 7; break;
                case 2:
                    day = 90; break;
                case 3:
                    day = -1; break;
            }
            AppConfig.UpdateFrequency = day;
        }

        private int GetUpdateSelectIndex()
        {
            int index = 1;
            switch(AppConfig.UpdateFrequency)
            {
                case 7:
                    index = 0; break;
                case 90:
                    index = 2; break;
                case -1:
                    index = 3; break;
            }
            return index;
        }

        private int GetEngineSelectIndex()
        {
            string[] urls = AppConfig.EngineUrlsDic.Values.ToArray();
            for(int i = 0; i < urls.Length; i++)
            {
                if(AppConfig.EngineUrl.Equals(urls[i])) return i;
            }
            return cmbEngine.Items.Count - 1;
        }
    }
}
