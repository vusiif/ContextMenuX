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
            using(Process current = Process.GetCurrentProcess())
            {
                foreach(Process process in Process.GetProcessesByName(current.ProcessName))
                {
                    using(process)
                    {
                        if(process.Id == current.Id) continue;
                        if(process.MainModule.FileName == current.MainModule.FileName)
                        {
                            const int SW_RESTORE = 9;
                            ShowWindowAsync(process.MainWindowHandle, SW_RESTORE);
                            SetForegroundWindow(process.MainWindowHandle);
                            return true;
                        }
                    }
                }
                return false;
            }
        }

        /// <summary>重启单实例程序</summary>
        public static void Restart()
        {
            using var current = Process.GetCurrentProcess();
            var start = new ProcessStartInfo(Path.Combine(Application.StartupPath, ShellCommand.LauncherFileName))
            {
                UseShellExecute = false
            };
            start.ArgumentList.Add(ShellCommand.RestartSwitch);
            start.ArgumentList.Add(current.Id.ToString(CultureInfo.InvariantCulture));
            start.ArgumentList.Add(current.StartTime.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture));
            start.ArgumentList.Add(Application.ExecutablePath);
            using Process launcher = Process.Start(start);
            var exit = new CancelEventArgs();
            Application.Exit(exit);
            if(exit.Cancel && launcher != null && !launcher.HasExited)
            {
                try { launcher.Kill(); }
                catch(InvalidOperationException) { }
            }
        }
    }
}
