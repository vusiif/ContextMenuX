using ContextMenuX.Controls;
using ContextMenuX.Methods;
using Microsoft.Win32;
using System.Reflection;

internal static class OpenWithActionSmoke
{
    internal static void Run(string root, string output, Action<bool, string> check)
    {
        string executable = Path.Combine(output, "open-with-" + Guid.NewGuid().ToString("N") + ".exe");
        string applicationName = Path.GetFileName(executable);
        string applicationsPath = root + @"\OpenWithActions\Applications";
        string commandPath = $@"{applicationsPath}\{applicationName}\shell\open\command";
        string command = CommandTemplate.Compose(executable, "");
        string editedCommand = CommandTemplate.Compose(executable, "/p");
        Type itemType = typeof(RegistryEx).Assembly.GetType("ContextMenuX.Controls.OpenWithItem", true)!;
        PropertyInfo visible = itemType.GetProperty("ItemVisible")!;
        PropertyInfo template = itemType.GetProperty("ItemCommand")!;

        MyListItem CreateRow() => (MyListItem)Activator.CreateInstance(itemType,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new object[] { commandPath, executable }, null)!;

        static bool Refuses(Action action)
        {
            try { action(); }
            catch(TargetInvocationException error) when(error.InnerException is IOException) { return true; }
            return false;
        }

        using var applications = RegistryEx.GetRegistryKey(applicationsPath, true, true);
        try
        {
            File.Copy(Path.Combine(Environment.SystemDirectory, "notepad.exe"), executable);
            using var item = CreateRegisteredRow();
            using(var application = applications.OpenSubKey(applicationName, true)!)
            using(var key = application.OpenSubKey(@"shell\open\command", true)!)
            {
                visible.SetValue(item, false);
                check(application.GetValue("NoOpenWith") is "", "OpenWith hiding adds the expected marker");
                application.SetValue("NoOpenWith", 9, RegistryValueKind.DWord);
                visible.SetValue(item, false);
                check(application.GetValueKind("NoOpenWith") == RegistryValueKind.DWord && application.GetValue("NoOpenWith") is 9,
                    "Hiding an already hidden OpenWith registration preserves its marker data");
                visible.SetValue(item, true);
                check(application.GetValue("NoOpenWith") == null, "Showing an OpenWith registration removes its marker");

                template.SetValue(item, editedCommand);
                key.SetValue("", command);
                File.Delete(executable);
                using var unavailable = CreateRow();
                check(unavailable.Text == applicationName, "OpenWith keeps a readable row if its file disappears");
                check(Refuses(() => template.SetValue(item, editedCommand)) && key.GetValue("") is string stored && stored == command,
                    "OpenWith command edit refuses a cached path whose executable has disappeared");
            }

            applications.DeleteSubKeyTree(applicationName);
            check(Refuses(() => visible.SetValue(item, false)) && !applications.GetSubKeyNames().Contains(applicationName),
                "Hiding a stale OpenWith row cannot recreate its removed registration");
        }
        finally { File.Delete(executable); }

        MyListItem CreateRegisteredRow()
        {
            using var key = applications.CreateSubKey(applicationName + @"\shell\open\command");
            key.SetValue("", command);
            return CreateRow();
        }
    }
}
