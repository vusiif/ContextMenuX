using Microsoft.Win32;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ContextMenuX.Methods
{
    /// <summary>外部程序</summary>
    public static class ExternalProgram
    {
        /// <summary>在Regedit中跳转指定路径并定位指定键名</summary>
        /// <param name="regPath">注册表项路径</param>
        /// <param name="valueName">注册表键名</param>
        /// <param name="moreOpen">窗口是否多开</param>
        public static void JumpRegEdit(string regPath, string valueName = null, bool moreOpen = false)
        {
            try { JumpRegEditCore(regPath, valueName, moreOpen); }
            catch(Exception error) when(error is ArgumentException or InvalidOperationException or Win32Exception
                or UnauthorizedAccessException or IOException)
            {
                AppMessageBox.Show("无法在注册表编辑器中定位此项。\r\n" + error.Message);
            }
        }

        private static void JumpRegEditCore(string regPath, string valueName, bool moreOpen)
        {
            //还有一种方法，修改HKCU\Software\Microsoft\Windows\CurrentVersion\Applets\Regedit
            //中的LastKey键值（记录上次关闭注册表编辑器时的注册表路径）为要跳转的注册表项路径regPath，
            //再使用Process.Start("regedit.exe", "-m")打开注册表编辑器
            //优点：代码少、不会有Bug。缺点：不能定位具体键，没有逐步展开效果
            if(regPath == null) return;
            IntPtr hMain = FindWindow("RegEdit_RegEdit", null);
            Process launched;
            if(hMain != IntPtr.Zero && !moreOpen)
            {
                GetWindowThreadProcessId(hMain, out int id);
                launched = Process.GetProcessById(id);
            }
            else
            {
                hMain = IntPtr.Zero;
                launched = Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "regedit.exe"), "-m");
            }
            using Process process = launched;
            if(process == null || !process.WaitForInputIdle(5000)) return;
            if(hMain == IntPtr.Zero) hMain = process.MainWindowHandle;
            if(hMain == IntPtr.Zero) return;

            ShowWindowAsync(hMain, SW_SHOWNORMAL);
            SetForegroundWindow(hMain);
            IntPtr hTree = FindWindowEx(hMain, IntPtr.Zero, "SysTreeView32", null);
            IntPtr hList = FindWindowEx(hMain, IntPtr.Zero, "SysListView32", null);
            if(hTree == IntPtr.Zero) return;

            SetForegroundWindow(hTree);
            SetFocus(hTree);
            if(!process.WaitForInputIdle(5000)) return;
            SendMessage(hTree, WM_KEYDOWN, VK_HOME, IntPtr.Zero);
            Thread.Sleep(100);
            if(!process.WaitForInputIdle(5000)) return;
            SendMessage(hTree, WM_KEYDOWN, VK_RIGHT, IntPtr.Zero);
            foreach(char chr in regPath)
            {
                if(!process.WaitForInputIdle(5000)) return;
                if(chr == '\\')
                {
                    Thread.Sleep(100);
                    SendMessage(hTree, WM_KEYDOWN, VK_RIGHT, IntPtr.Zero);
                }
                else
                {
                    SendMessage(hTree, WM_CHAR, (nint)chr, IntPtr.Zero);
                }
            }

            if(hList == IntPtr.Zero || string.IsNullOrEmpty(valueName)) return;
            using(RegistryKey key = RegistryEx.GetRegistryKey(regPath))
            {
                if(key?.GetValue(valueName) == null) return;
            }
            Thread.Sleep(100);
            SetForegroundWindow(hList);
            SetFocus(hList);
            if(!process.WaitForInputIdle(5000)) return;
            SendMessage(hList, WM_KEYDOWN, VK_HOME, IntPtr.Zero);
            foreach(char chr in valueName)
            {
                if(!process.WaitForInputIdle(5000)) return;
                SendMessage(hList, WM_CHAR, (nint)chr, IntPtr.Zero);
            }
        }

        /// <summary>在Explorer中选中指定文件或文件夹</summary>
        /// <param name="filePath">文件或文件夹路径</param>
        /// <param name="moreOpen">窗口是否多开</param>
        public static void JumpExplorer(string filePath, bool moreOpen = false)
        {
            if(string.IsNullOrWhiteSpace(filePath) || filePath.Contains('"')) return;
            filePath = Path.TrimEndingDirectorySeparator(filePath);
            if(!moreOpen)
            {
                IntPtr pidlList = ILCreateFromPathW(filePath);
                if(pidlList == IntPtr.Zero) return;
                try { SHOpenFolderAndSelectItems(pidlList, 0, IntPtr.Zero, 0); }
                finally { ILFree(pidlList); }
            }
            else
            {
                using(Process process = new Process())
                {
                    process.StartInfo.FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                    try
                    {
                        if(Path.IsPathFullyQualified(filePath) && filePath == Path.GetPathRoot(filePath))
                        {
                            OpenDirectory(filePath);
                            return;
                        }
                        process.StartInfo.Arguments = $"/select,\"{filePath.TrimEnd('\\', '/')}\"";
                        process.Start();
                    }
                    catch(Exception error) when(error is Win32Exception or InvalidOperationException)
                    {
                        AppMessageBox.Show("无法在文件资源管理器中定位此项。\r\n" + error.Message);
                    }
                }
            }
        }

        /// <summary>在Explorer中打开指定目录</summary>
        /// <param name="dirPath">目录路径</param>
        public static void OpenDirectory(string dirPath)
        {
            if(!Directory.Exists(dirPath)) return;
            using(Process process = new Process())
            {
                process.StartInfo.FileName = dirPath;
                process.StartInfo.UseShellExecute = true;
                process.Start();
            }
        }

        /// <summary>打开文件或文件夹的属性对话框</summary>
        /// <param name="filePath">文件或文件夹路径</param>
        public static bool ShowPropertiesDialog(string filePath)
        {
            SHELLEXECUTEINFO info = new SHELLEXECUTEINFO
            {
                lpVerb = "Properties",
                //显示详细信息选项卡, 此处有语言差异
                //lpParameters = ResourceString.GetDirectString("@shell32.dll,-31433"),//"详细信息",
                lpFile = filePath,
                nShow = SW_SHOW,
                fMask = SEE_MASK_INVOKEIDLIST,
                cbSize = Marshal.SizeOf(typeof(SHELLEXECUTEINFO))
            };
            return ShellExecuteEx(ref info);
        }

        /// <summary>打开指定未关联打开方式的扩展名的打开方式对话框</summary>
        /// <param name="extension">文件扩展名</param>
        public static async Task ShowOpenWithDialog(string extension)
        {
            try
            {
                await WithOpenWithFileAsync(extension, async path =>
                {
                    using Process process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, Verb = "openas" });
                    // The shell can delegate this request to an existing process without returning a handle.
                    if(process == null) await Task.Delay(TimeSpan.FromMinutes(1));
                    else await process.WaitForExitAsync();
                });
            }
            catch(Win32Exception error) when(error.NativeErrorCode == 1223) { }
            catch(Exception error)
            {
                AppMessageBox.Show("打开方式操作未完成。\r\n" + error.Message);
            }
        }

        internal static async Task WithOpenWithFileAsync(string extension, Func<string, Task> open)
        {
            if(string.IsNullOrWhiteSpace(extension) || extension[0] != '.' || extension.EndsWith('.')
                || char.IsWhiteSpace(extension[^1]) || extension.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new ArgumentException("文件扩展名无效。", nameof(extension));

            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + extension);
            using(File.Open(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
            void CleanUp()
            {
                var file = new FileInfo(path);
                if(file.Exists && file.Length == 0 && (file.Attributes & FileAttributes.ReparsePoint) == 0)
                    File.Delete(path);
            }
            void OnExit(object sender, EventArgs args)
            {
                try { CleanUp(); }
                catch(Exception error) when(error is IOException or UnauthorizedAccessException) { Trace.WriteLine(error); }
            }
            Application.ApplicationExit += OnExit;
            try { await open(path); }
            finally
            {
                Application.ApplicationExit -= OnExit;
                CleanUp();
            }
        }

        /// <summary>重启Explorer</summary>
        public static void RestartExplorer()
        {
            using(Process process = new Process())
            {
                //有些系统有tskill.exe可以直接调用tskill explorer命令
                process.StartInfo = new ProcessStartInfo
                {
                    FileName = Path.Combine(Environment.SystemDirectory, "taskkill.exe"),
                    Arguments = "-f -im explorer.exe",
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                process.Start();
                process.WaitForExit();
                process.StartInfo = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"));
                process.Start();
            }
        }

        /// <summary>调用默认浏览器打开指定网址</summary>
        /// <param name="url">网址</param>
        public static void OpenWebUrl(string url)
        {
            if(!Uri.TryCreate(url, UriKind.Absolute, out Uri uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)) return;
            using(Process process = new Process())
            {
                // Use the Windows shell to launch the default browser.
                process.StartInfo = new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true };
                process.Start();
            }
        }

        /// <summary>导出指定注册表项的.reg文件</summary>
        /// <param name="regPath">注册表项路径</param>
        /// <param name="filePath">.reg文件保存路径</param>
        public static void ExportRegistry(string regPath, string filePath)
        {
            using(var key = RegistryEx.GetRegistryKey(regPath))
                if(key == null) throw new IOException("注册表项不存在，未生成导出备份。");
            string output = Path.GetFullPath(filePath);
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            string temporary = output + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using(var process = new Process())
                {
                    process.StartInfo = new ProcessStartInfo
                    {
                        FileName = Path.Combine(Environment.SystemDirectory, "reg.exe"),
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        WindowStyle = ProcessWindowStyle.Hidden,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true
                    };
                    foreach(string argument in new[] { "export", regPath, temporary, "/y" })
                        process.StartInfo.ArgumentList.Add(argument);
                    process.Start();
                    var standardOutput = process.StandardOutput.ReadToEndAsync();
                    var standardError = process.StandardError.ReadToEndAsync();
                    if(!process.WaitForExit(30000))
                    {
                        process.Kill(true);
                        process.WaitForExit();
                        throw new TimeoutException("注册表导出超时，未继续删除。");
                    }
                    string error = standardError.GetAwaiter().GetResult();
                    _ = standardOutput.GetAwaiter().GetResult();
                    if(process.ExitCode != 0) throw new IOException("注册表导出失败：" + error.Trim());
                }
                using(var reader = new StreamReader(temporary, System.Text.Encoding.Unicode, true))
                    if(reader.ReadLine() != "Windows Registry Editor Version 5.00")
                        throw new IOException("注册表导出文件校验失败。");
                File.Move(temporary, output, true);
            }
            finally { if(File.Exists(temporary)) File.Delete(temporary); }
        }
        /// <summary>打开记事本显示指定文本</summary>
        /// <param name="text">要显示的文本</param>
        public static void OpenNotepadWithText(string text)
        {
            using(Process process = Process.Start(Path.Combine(Environment.SystemDirectory, "notepad.exe")))
            {
                process.WaitForInputIdle();
                IntPtr handle = FindWindowEx(process.MainWindowHandle, IntPtr.Zero, "Edit", null);
                SendTextMessage(handle, WM_SETTEXT, 0, text);
            }
        }

        private const int SW_SHOWNORMAL = 1;
        private const int SW_SHOW = 5;
        private const uint SEE_MASK_INVOKEIDLIST = 12;
        private const int WM_SETTEXT = 0xC;
        private const int WM_KEYDOWN = 0x100;
        private const int WM_CHAR = 0x102;
        private const int VK_HOME = 0x24;
        private const int VK_RIGHT = 0x27;

        [DllImport("user32.dll")]
        private static extern bool ShowWindowAsync(IntPtr hWnd, int cmdShow);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool SetFocus(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern int GetWindowThreadProcessId(IntPtr hwnd, out int ID);

        [DllImport("user32.dll")]
        private static extern IntPtr FindWindow(string lpszClass, string lpszWindow);

        [DllImport("user32.dll")]
        private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChild, string lpszClass, string lpszWindow);

        [DllImport("user32.dll", EntryPoint = "SendMessageW", ExactSpelling = true)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int message, nint wParam, IntPtr lParam);

        [DllImport("user32.dll", EntryPoint = "SendMessageW", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern IntPtr SendTextMessage(IntPtr hWnd, int message, nint wParam, string lParam);

        [DllImport("shell32.dll", ExactSpelling = true)]
        private static extern void ILFree(IntPtr pidlList);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern IntPtr ILCreateFromPathW(string pszPath);

        [DllImport("shell32.dll", ExactSpelling = true)]
        private static extern IntPtr SHOpenFolderAndSelectItems(IntPtr pidlList, uint cild, IntPtr children, uint dwFlags);

        [DllImport("shell32.dll", CharSet = CharSet.Auto)]
        private static extern bool ShellExecuteEx(ref SHELLEXECUTEINFO lpExecInfo);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct SHELLEXECUTEINFO
        {
            public int cbSize;
            public uint fMask;
            public IntPtr hwnd;
            [MarshalAs(UnmanagedType.LPTStr)]
            public string lpVerb;
            [MarshalAs(UnmanagedType.LPTStr)]
            public string lpFile;
            [MarshalAs(UnmanagedType.LPTStr)]
            public string lpParameters;
            [MarshalAs(UnmanagedType.LPTStr)]
            public string lpDirectory;
            public int nShow;
            public IntPtr hInstApp;
            public IntPtr lpIDList;
            [MarshalAs(UnmanagedType.LPTStr)]
            public string lpClass;
            public IntPtr hkeyClass;
            public uint dwHotKey;
            public IntPtr hIcon;
            public IntPtr hProcess;
        }
    }
}
