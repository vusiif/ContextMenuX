using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Globalization;
using System.Windows.Forms;

namespace ContextMenuX.Methods
{
    public static class SingleInstance
    {
        [DllImport("user32.dll")]
        private static extern bool ShowWindowAsync(IntPtr hWnd, int cmdShow);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        /// <summary>判断单实例程序是否正在运行</summary>
        /// <remarks>若正在运行激活窗口</remarks>
        public static bool IsRunning()
        {
            using var current = Process.GetCurrentProcess();
            string executable = current.MainModule?.FileName;
            if(string.IsNullOrEmpty(executable)) return false;
            int session = current.SessionId;
            Process[] candidates = Process.GetProcessesByName(current.ProcessName);
            try
            {
                foreach(Process process in candidates)
                {
                    if(process.Id == current.Id) continue;
                    try
                    {
                        if(process.SessionId == session
                            && string.Equals(process.MainModule?.FileName, executable, StringComparison.OrdinalIgnoreCase))
                        {
                            const int SW_RESTORE = 9;
                            ShowWindowAsync(process.MainWindowHandle, SW_RESTORE);
                            SetForegroundWindow(process.MainWindowHandle);
                            return true;
                        }
                    }
                    catch(Exception error) when(error is Win32Exception || error is InvalidOperationException)
                    {
                        // A process with the same name can belong to another user or exit during enumeration.
                        Trace.WriteLine(error.Message);
                    }
                }
                return false;
            }
            finally
            {
                foreach(Process process in candidates) process.Dispose();
            }
        }

        /// <summary>重启单实例程序</summary>
        public static void Restart()
        {
            try { Restart(null); }
            catch(Exception error) when(error is Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException)
            {
                AppMessageBox.Show("自动重启失败，请手动重启程序。\r\n" + error.Message);
            }
        }

        internal static string RestartHelper => Path.Combine(Application.StartupPath, ShellCommand.LauncherFileName);

        internal static void Restart(Action afterExit)
        {
            if(!File.Exists(RestartHelper)) throw new FileNotFoundException("找不到重启助手：" + RestartHelper);
            using var current = Process.GetCurrentProcess();
            var start = new ProcessStartInfo(RestartHelper)
            {
                UseShellExecute = false
            };
            start.ArgumentList.Add(ShellCommand.RestartSwitch);
            start.ArgumentList.Add(current.Id.ToString(CultureInfo.InvariantCulture));
            start.ArgumentList.Add(current.StartTime.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture));
            start.ArgumentList.Add(Application.ExecutablePath);
            using Process launcher = Process.Start(start) ?? throw new IOException("未能启动重启助手。");
            var exit = new CancelEventArgs();
            Application.Exit(exit);
            if(!exit.Cancel)
            {
                // FormClosing persists the window size in the old Config directory.
                afterExit?.Invoke();
            }
            else if(!launcher.HasExited)
            {
                try { launcher.Kill(); }
                catch(InvalidOperationException) { }
            }
        }
    }
}
