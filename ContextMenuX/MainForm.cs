using ContextMenuX.Controls;
using ContextMenuX.Methods;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace ContextMenuX
{
    sealed class MainForm : MyMainForm
    {
        public MainForm()
        {
            this.TopMost = AppConfig.TopMost;
            this.Size = AppConfig.MainFormSize;
            this.Text = "ContextMenuX " + typeof(MainForm).Assembly.GetName().Version.ToString(3) + " — " + AppString.General.AppName;
            this.Controls.Add(explorerRestarter);
            ToolBar.AddButtons(ToolBarButtons);
            MainBody.Controls.AddRange(MainControls);
            ToolBarButtons[3].CanBeSelected = false;
            ToolBarButtons[3].MouseDown += (sender, e) => RefreshApp();
            ToolBar.SelectedButtonChanged += (sender, e) => SwitchTab();
            SideBar.HoverIndexChanged += (sender, e) => ShowItemInfo();
            SideBar.SelectIndexChanged += (sender, e) => { if(!switchingTab) SwitchItem(); };
            this.Shown += (sender, e) => FirstRunDownloadLanguage();
            this.FormClosing += (sender, e) => CloseMainForm();
            HoveredToShowItemPath();
            DragDropToAnalysis();
            AddContextMenus();
            ResizeSideBar();
            loadTimer.Tick += LoadNextBatch;
            JumpItem(0, 0);
        }

        readonly MyToolBarButton[] ToolBarButtons =
        {
            new MyToolBarButton(AppImage.Home, AppString.ToolBar.Home),
            new MyToolBarButton(AppImage.Type, AppString.ToolBar.Type),
            new MyToolBarButton(AppImage.Star, AppString.ToolBar.Rule),
            new MyToolBarButton(AppImage.Refresh, AppString.ToolBar.Refresh),
            new MyToolBarButton(AppImage.About, AppString.ToolBar.About)
        };

        private Control[] mainControls;
        private Control[] MainControls => mainControls ??= new Control[]
        {
            shellList, shellNewList, sendToList, openWithList, winXList,
            enhanceMenusList, detailedEditList, guidBlockedList, iEList,
            appSettingBox, languagesBox, dictionariesBox, aboutMeBox
        };

        readonly ShellList shellList = new ShellList();
        readonly ShellNewList shellNewList = new ShellNewList();
        readonly SendToList sendToList = new SendToList();
        readonly OpenWithList openWithList = new OpenWithList();
        readonly WinXList winXList = new WinXList();

        readonly EnhanceMenusList enhanceMenusList = new EnhanceMenusList();
        readonly DetailedEditList detailedEditList = new DetailedEditList();
        readonly GuidBlockedList guidBlockedList = new GuidBlockedList();
        readonly IEList iEList = new IEList();

        readonly AppSettingBox appSettingBox = new AppSettingBox();
        readonly LanguagesBox languagesBox = new LanguagesBox();
        readonly DictionariesBox dictionariesBox = new DictionariesBox();
        readonly ReadOnlyRichTextBox aboutMeBox = new ReadOnlyRichTextBox();
        readonly ExplorerRestarter explorerRestarter = new ExplorerRestarter();

        static readonly string[] GeneralItems =
        {
            AppString.SideBar.File,
            AppString.SideBar.Folder,
            AppString.SideBar.Directory,
            AppString.SideBar.Background,
            AppString.SideBar.Desktop,
            AppString.SideBar.Drive,
            AppString.SideBar.AllObjects,
            AppString.SideBar.Computer,
            AppString.SideBar.RecycleBin,
            AppString.SideBar.Library,
            null,
            AppString.SideBar.New,
            AppString.SideBar.SendTo,
            AppString.SideBar.OpenWith,
            null,
            AppString.SideBar.WinX
        };
        static readonly string[] GeneralItemInfos =
        {
            AppString.StatusBar.File,
            AppString.StatusBar.Folder,
            AppString.StatusBar.Directory,
            AppString.StatusBar.Background,
            AppString.StatusBar.Desktop,
            AppString.StatusBar.Drive,
            AppString.StatusBar.AllObjects,
            AppString.StatusBar.Computer,
            AppString.StatusBar.RecycleBin,
            AppString.StatusBar.Library,
            null,
            AppString.StatusBar.New,
            AppString.StatusBar.SendTo,
            AppString.StatusBar.OpenWith,
            null,
            AppString.StatusBar.WinX
        };

        static readonly string[] TypeItems =
        {
            AppString.SideBar.LnkFile,
            AppString.SideBar.UwpLnk,
            AppString.SideBar.ExeFile,
            null,
            AppString.SideBar.CustomExtension,
            AppString.SideBar.PerceivedType,
            AppString.SideBar.DirectoryType,
            null,
            AppString.SideBar.UnknownType,
            AppString.SideBar.MenuAnalysis
        };
        static readonly string[] TypeItemInfos =
        {
            AppString.StatusBar.LnkFile,
            AppString.StatusBar.UwpLnk,
            AppString.StatusBar.ExeFile,
            null,
            AppString.StatusBar.CustomExtension,
            AppString.StatusBar.PerceivedType,
            AppString.StatusBar.DirectoryType,
            null,
            AppString.StatusBar.UnknownType,
            AppString.StatusBar.MenuAnalysis
        };

        static readonly string[] OtherRuleItems =
        {
            AppString.SideBar.EnhanceMenu,
            AppString.SideBar.DetailedEdit,
            null,
            AppString.SideBar.DragDrop,
            AppString.SideBar.PublicReferences,
            AppString.SideBar.CustomRegPath,
            null,
            AppString.SideBar.GuidBlocked,
            AppString.SideBar.IEMenu
        };
        static readonly string[] OtherRuleItemInfos =
        {
            AppString.StatusBar.EnhanceMenu,
            AppString.StatusBar.DetailedEdit,
            null,
            AppString.StatusBar.DragDrop,
            AppString.StatusBar.PublicReferences,
            AppString.StatusBar.CustomRegPath,
            null,
            AppString.StatusBar.GuidBlocked,
            AppString.StatusBar.IEMenu
        };

        static readonly string[] AboutItems =
        {
            AppString.SideBar.AppSetting,
            AppString.SideBar.AppLanguage,
            AppString.SideBar.Dictionaries,
            AppString.SideBar.AboutApp
        };

        static readonly string[] SettingItems =
        {
            AppString.Other.TopMost,
            null,
            AppString.Other.ShowFilePath,
            AppString.Other.HideDisabledItems,
            null,
            AppString.Other.OpenMoreRegedit,
            AppString.Other.OpenMoreExplorer,
        };

        static readonly ShellList.Scenes[] GeneralShellScenes =
        {
            ShellList.Scenes.File,
            ShellList.Scenes.Folder,
            ShellList.Scenes.Directory,
            ShellList.Scenes.Background,
            ShellList.Scenes.Desktop,
            ShellList.Scenes.Drive,
            ShellList.Scenes.AllObjects,
            ShellList.Scenes.Computer,
            ShellList.Scenes.RecycleBin,
            ShellList.Scenes.Library
        };

        static readonly ShellList.Scenes?[] TypeShellScenes =
        {
            ShellList.Scenes.LnkFile,
            ShellList.Scenes.UwpLnk,
            ShellList.Scenes.ExeFile,
            null,
            ShellList.Scenes.CustomExtension,
            ShellList.Scenes.PerceivedType,
            ShellList.Scenes.DirectoryType,
            null,
            ShellList.Scenes.UnknownType,
            ShellList.Scenes.MenuAnalysis
        };

        readonly int[] lastItemIndex = new int[5];
        private bool switchingTab;

        public void JumpItem(int toolBarIndex, int sideBarIndex)
        {
            lastItemIndex[toolBarIndex] = sideBarIndex;
            if(ToolBar.SelectedIndex != toolBarIndex) ToolBar.SelectedIndex = toolBarIndex;
            else if(SideBar.SelectedIndex != sideBarIndex) SideBar.SelectedIndex = sideBarIndex;
            else SwitchItem();
        }

        private void RefreshApp()
        {
            StopLoading();
            this.Cursor = Cursors.WaitCursor;
            ObjectPath.FilePathDic.Clear();
            AppConfig.ReloadConfig();
            GuidInfo.ReloadDics();
            XmlDicHelper.ReloadDics();
            this.SwitchItem();
            this.Cursor = Cursors.Default;
        }

        private void SwitchTab()
        {
            switchingTab = true;
            try
            {
                switch(ToolBar.SelectedIndex)
                {
                    case 0: SideBar.ItemNames = GeneralItems; break;
                    case 1: SideBar.ItemNames = TypeItems; break;
                    case 2: SideBar.ItemNames = OtherRuleItems; break;
                    case 4: SideBar.ItemNames = AboutItems; break;
                }
                SideBar.SelectedIndex = lastItemIndex[ToolBar.SelectedIndex];
            }
            finally { switchingTab = false; }
            SwitchItem();
        }

        private readonly Timer loadTimer = new Timer { Interval = 15 };
        private IEnumerator<object> pendingSteps;
        private MyList loadingList;
        private bool processingBatch;
        internal Action<Exception> ReportPageError { get; set; } =
            error => AppMessageBox.Show("加载未完成，请刷新重试。\r\n" + error.Message);
        internal bool IsPageLoading => pendingSteps != null;

        internal void ReloadCurrentPage() => SwitchItem();

        private void StartLoading(MyList list, IEnumerable<object> steps)
        {
            list.DeferOffscreenContent = true;
            loadingList = list;
            pendingSteps = steps.GetEnumerator();
            list.Enabled = false;
            list.Visible = true;
            list.UseWaitCursor = true;
            loadTimer.Start();
        }

        // Create and update controls on the UI thread. Yield between rows or XML groups.
        private void LoadNextBatch(object sender, EventArgs e)
        {
            // Keep the timer running so elapsed work counts towards its interval.
            // A nested dialog can pump messages, but must not re-enter MoveNext.
            if(processingBatch || pendingSteps == null) return;
            processingBatch = true;
            var steps = pendingSteps;
            var list = loadingList;
            var elapsed = Stopwatch.StartNew();
            list.SuspendLayout();
            try
            {
                while(elapsed.ElapsedMilliseconds < 15)
                {
                    if(steps != pendingSteps) return;
                    if(steps.MoveNext())
                    {
                        // No rows ready yet. Return to the message loop instead of polling in this batch.
                        if(steps.Current is System.Threading.Tasks.Task) return;
                        continue;
                    }
                    if(steps != pendingSteps) return;
                    StopLoading();
                    SuspendMainBodyWhenMove = list.Controls.Count > 50;
                    return;
                }
            }
            catch(Exception exception)
            {
                if(steps != pendingSteps) return;
                StopLoading();
                list.ClearItems();
                ReportPageError(exception);
            }
            finally
            {
                processingBatch = false;
                if(!list.IsDisposed) list.ResumeLayout();
            }
        }

        private void StopLoading()
        {
            if(pendingSteps == null) return;
            loadTimer.Stop();
            pendingSteps.Dispose();
            pendingSteps = null;
            loadingList.DeferOffscreenContent = false;
            loadingList.UseWaitCursor = false;
            loadingList.Enabled = true;
            loadingList = null;
        }

        protected override void Dispose(bool disposing)
        {
            if(disposing)
            {
                StopLoading();
                loadTimer.Dispose();
            }
            base.Dispose(disposing);
        }

        private void SwitchItem()
        {
            StopLoading();
            var controls = MainControls;
            MainBody.CancelPendingWheel();
            MainBody.SuspendLayout();
            foreach(Control control in controls) control.SuspendLayout();
            try
            {
                foreach(Control control in controls)
                {
                    control.Visible = false;
                    if(control is MyList list) list.ClearItems();
                }
                if(SideBar.SelectedIndex == -1) return;
                switch(ToolBar.SelectedIndex)
                {
                    case 0: SwitchGeneralItem(); break;
                    case 1: SwitchTypeItem(); break;
                    case 2: SwitchOtherRuleItem(); break;
                    case 4: SwitchAboutItem(); break;
                }
                lastItemIndex[ToolBar.SelectedIndex] = SideBar.SelectedIndex;
                this.SuspendMainBodyWhenMove = controls.Any(control => control.Controls.Count > 50);
            }
            finally
            {
                foreach(Control control in controls) control.ResumeLayout(control.Visible);
                MainBody.ResumeLayout();
            }
        }

        private void ShowItemInfo()
        {
            if(SideBar.HoveredIndex >= 0)
            {
                int i = SideBar.HoveredIndex;
                switch(ToolBar.SelectedIndex)
                {
                    case 0:
                        StatusBar.Text = GeneralItemInfos[i]; return;
                    case 1:
                        StatusBar.Text = TypeItemInfos[i]; return;
                    case 2:
                        StatusBar.Text = OtherRuleItemInfos[i]; return;
                }
            }
            StatusBar.Text = MyStatusBar.DefaultText;
        }

        private void HoveredToShowItemPath()
        {
            foreach(Control ctr in MainBody.Controls)
            {
                if(ctr is MyList list && list != appSettingBox)
                {
                    list.HoveredItemChanged += (sender, e) =>
                    {
                        if(!AppConfig.ShowFilePath) return;
                        MyListItem item = list.HoveredItem;
                        if(item == null) { StatusBar.Text = MyStatusBar.DefaultText; return; }
                        foreach(string prop in new[] { "ItemFilePath", "RegPath", "GroupPath", "SelectedPath" })
                        {
                            string path = item.GetType().GetProperty(prop)?.GetValue(item, null)?.ToString();
                            if(!path.IsNullOrWhiteSpace()) { StatusBar.Text = path; return; }
                        }
                        StatusBar.Text = item.Text;
                    };
                }
            }
        }

        private void DragDropToAnalysis()
        {
            var droper = new ElevatedFileDroper(this);
            droper.DragDrop += (sender, e) =>
            {
                if(droper.DropFilePaths.Length == 0) return;
                ShellList.CurrentFileObjectPath = droper.DropFilePaths[0];
                JumpItem(1, 9);
            };
        }

        private void SwitchGeneralItem()
        {
            switch(SideBar.SelectedIndex)
            {
                case 11:
                    StartLoading(shellNewList, shellNewList.LoadSteps()); break;
                case 12:
                    sendToList.LoadItems(); sendToList.Visible = true; break;
                case 13:
                    StartLoading(openWithList, openWithList.LoadSteps()); break;
                case 15:
                    winXList.LoadItems(); winXList.Visible = true; break;
                default:
                    shellList.Scene = GeneralShellScenes[SideBar.SelectedIndex];
                    StartLoading(shellList, shellList.LoadSteps()); break;
            }
        }

        private void SwitchTypeItem()
        {
            shellList.Scene = (ShellList.Scenes)TypeShellScenes[SideBar.SelectedIndex];
            StartLoading(shellList, shellList.LoadSteps());
        }

        private void SwitchOtherRuleItem()
        {
            switch(SideBar.SelectedIndex)
            {
                case 0:
                    enhanceMenusList.ScenePath = null; StartLoading(enhanceMenusList, enhanceMenusList.LoadSteps()); break;
                case 1:
                    detailedEditList.GroupGuid = Guid.Empty; StartLoading(detailedEditList, detailedEditList.LoadSteps()); break;
                case 3:
                    shellList.Scene = ShellList.Scenes.DragDrop; StartLoading(shellList, shellList.LoadSteps()); break;
                case 4:
                    shellList.Scene = ShellList.Scenes.CommandStore; StartLoading(shellList, shellList.LoadSteps()); break;
                case 5:
                    shellList.Scene = ShellList.Scenes.CustomRegPath; StartLoading(shellList, shellList.LoadSteps()); break;
                case 7:
                    guidBlockedList.LoadItems(); guidBlockedList.Visible = true; break;
                case 8:
                    iEList.LoadItems(); iEList.Visible = true; break;
            }
        }

        private void SwitchAboutItem()
        {
            switch(SideBar.SelectedIndex)
            {
                case 0:
                    appSettingBox.LoadItems(); appSettingBox.Visible = true;
                    break;
                case 1:
                    languagesBox.LoadLanguages(); languagesBox.Visible = true;
                    break;
                case 2:
                    dictionariesBox.LoadText(); dictionariesBox.Visible = true;
                    break;
                case 3:
                    if(aboutMeBox.TextLength == 0) aboutMeBox.LoadIni(AppString.Other.AboutApp);
                    aboutMeBox.Visible = true; break;
            }
        }

        private void ResizeSideBar()
        {
            SideBar.Width = 0;
            string[] strs = GeneralItems.Concat(TypeItems).Concat(OtherRuleItems).Concat(AboutItems).ToArray();
            Array.ForEach(strs, str => SideBar.Width = Math.Max(SideBar.Width, SideBar.GetItemWidth(str)));
        }

        private void AddContextMenus()
        {
            var dic = new Dictionary<MyToolBarButton, string[]>
            {
                { ToolBarButtons[0], GeneralItems },
                { ToolBarButtons[1], TypeItems },
                { ToolBarButtons[2], OtherRuleItems },
                { ToolBarButtons[4], SettingItems }
            };

            foreach(var item in dic)
            {
                ContextMenuStrip cms = new ContextMenuStrip();
                cms.MouseEnter += (sender, e) =>
                {
                    if(item.Key != ToolBar.SelectedButton) item.Key.Opacity = 0.2F;
                };
                cms.Closed += (sender, e) =>
                {
                    if(item.Key != ToolBar.SelectedButton) item.Key.Opacity = 0;
                };
                item.Key.MouseDown += (sender, e) =>
                {
                    if(e.Button != MouseButtons.Right) return;
                    if(sender == ToolBar.SelectedButton) return;
                    cms.Show(item.Key, e.Location);
                };
                for(int i = 0; i < item.Value.Length; i++)
                {
                    if(item.Value[i] == null) cms.Items.Add(new ToolStripSeparator());
                    else
                    {
                        ToolStripMenuItem tsi = new ToolStripMenuItem(item.Value[i]);
                        cms.Items.Add(tsi);
                        int toolBarIndex = ToolBar.Controls.GetChildIndex(item.Key);
                        int index = i;
                        if(toolBarIndex != 4)
                        {
                            tsi.Click += (sender, e) => JumpItem(toolBarIndex, index);
                            cms.Opening += (sender, e) => tsi.Checked = lastItemIndex[toolBarIndex] == index;
                        }
                        else
                        {
                            tsi.Click += (sender, e) =>
                            {
                                switch(index)
                                {
                                    case 0:
                                        AppConfig.TopMost = this.TopMost = !tsi.Checked; break;
                                    case 2:
                                        AppConfig.ShowFilePath = !tsi.Checked; break;
                                    case 3:
                                        AppConfig.HideDisabledItems = !tsi.Checked; SwitchItem(); break;
                                    case 5:
                                        AppConfig.OpenMoreRegedit = !tsi.Checked; break;
                                    case 6:
                                        AppConfig.OpenMoreExplorer = !tsi.Checked; break;
                                }
                            };
                            cms.Opening += (sender, e) =>
                            {
                                switch(index)
                                {
                                    case 0:
                                        tsi.Checked = this.TopMost; break;
                                    case 2:
                                        tsi.Checked = AppConfig.ShowFilePath; break;
                                    case 3:
                                        tsi.Checked = AppConfig.HideDisabledItems; break;
                                    case 5:
                                        tsi.Checked = AppConfig.OpenMoreRegedit; break;
                                    case 6:
                                        tsi.Checked = AppConfig.OpenMoreExplorer; break;
                                }
                            };
                        }
                    }
                }
            }
        }

        private async void FirstRunDownloadLanguage()
        {
            if(AppConfig.IsFirstRun && CultureInfo.CurrentUICulture.Name != "zh-CN")
            {
                if(AppMessageBox.Show("It is detected that you may be running this program for the first time,\n" +
                    "and your system display language is not simplified Chinese (zh-CN),\n" +
                    "do you need to download another language?",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    try
                    {
                        JumpItem(4, 1);
                        await languagesBox.ShowLanguageDialogAsync();
                    }
                    catch(Exception error)
                    {
                        if(!IsDisposed && !Disposing) AppMessageBox.Show(error.Message);
                    }
                }
            }
        }

        private void CloseMainForm()
        {
            try
            {
                if(explorerRestarter.Visible && AppMessageBox.Show(explorerRestarter.Text,
                    MessageBoxButtons.OKCancel) == DialogResult.OK) ExternalProgram.RestartExplorer();
            }
            catch(Exception error) { AppMessageBox.Show(error.Message); }
            this.Opacity = 0;
            explorerRestarter.Visible = false;
            this.WindowState = FormWindowState.Normal;
            try { AppConfig.MainFormSize = this.Size; }
            catch(Exception error) { AppMessageBox.Show("窗口尺寸保存失败。\r\n" + error.Message); }
        }
    }
}
