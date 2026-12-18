using ContextMenuX.Methods;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace ContextMenuX.ShellLauncher
{
    internal static class Program
    {
        private const uint ApartmentThreaded = 0x2;
        private const uint DisableOle1Dde = 0x4;

        [DllImport("ole32.dll", ExactSpelling = true)]
        private static extern int CoInitializeEx(IntPtr reserved, uint flags);

        [DllImport("ole32.dll", ExactSpelling = true)]
        private static extern void CoUninitialize();

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern IntPtr ShellExecuteW(IntPtr owner, string operation, string file,
            string parameters, string directory, int showCommand);

        [STAThread]
        private static int Main(string[] args)
        {
            if(args.Length == 0) return 1;
            try
            {
                if(args[0] == ShellCommand.RestartSwitch) return Restart(args);
                ShellCommand command = ShellCommand.Decode(args[0]).Expand(args, Environment.CommandLine);
                int initialized = CoInitializeEx(IntPtr.Zero, ApartmentThreaded | DisableOle1Dde);
                if(initialized < 0) return 1;
                try
                {
                    IntPtr result = ShellExecuteW(IntPtr.Zero, EmptyToNull(command.Verb), command.FileName,
                        EmptyToNull(command.Arguments), EmptyToNull(command.Directory), command.WindowStyle);
                    if(result.ToInt64() > 32) return 0;
                    return result == IntPtr.Zero ? 1 : (int)result;
                }
                finally { CoUninitialize(); }
            }
            catch(Exception ex) when(ex is ArgumentException or FormatException or InvalidOperationException or
                IOException or System.Text.Json.JsonException or Win32Exception)
            {
                return 1;
            }
        }

        private static string EmptyToNull(string value) => value.Length == 0 ? null : value;

        private static bool IsLocalExecutable(string baseDirectory, string executable) =>
            Path.IsPathFullyQualified(executable)
            && string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(baseDirectory)),
                Path.GetDirectoryName(Path.GetFullPath(executable)), StringComparison.OrdinalIgnoreCase);

        private static int Restart(string[] args)
        {
            if(args.Length != 4 || !int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out int id)
                || !long.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out long startTime))
                return 1;

            string executable = args[3];
            if(!IsLocalExecutable(AppContext.BaseDirectory, executable) || !File.Exists(executable))
                return 1;
            Process previous;
            try { previous = Process.GetProcessById(id); }
            catch(ArgumentException) { previous = null; }
            using(previous)
            {
                // A recycled PID is unrelated to the previous instance.
                try
                {
                    if(previous != null && !previous.HasExited && previous.StartTime.ToUniversalTime().Ticks == startTime
                        && !previous.WaitForExit(120000)) return 1;
                }
                catch(InvalidOperationException) when(previous != null && previous.HasExited) { }
                catch(Win32Exception) when(previous != null && previous.HasExited) { }
            }
            using Process next = Process.Start(new ProcessStartInfo(executable)
            {
                UseShellExecute = false,
                WorkingDirectory = AppContext.BaseDirectory
            });
            return next == null ? 1 : 0;
        }
    }
}
