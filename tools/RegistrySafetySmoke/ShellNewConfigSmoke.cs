using ContextMenuX.Methods;
using Microsoft.Win32;
using System.Reflection;

internal static class ShellNewConfigSmoke
{
    internal static void Run(string root, Action<bool, string> check)
    {
        Assembly assembly = typeof(RegistryTreeOperations).Assembly;
        MethodInfo set = assembly.GetType("ContextMenuX.Controls.ShellNewItem", true)!.GetMethod("SetBeforeSeparator", BindingFlags.Static | BindingFlags.NonPublic)!;
        string path = root + @"\ShellNewConfig";
        string config = path + @"\Config";
        Type appConfig = assembly.GetType("ContextMenuX.Methods.AppConfig", true)!;
        string backups = Path.Combine((string)appConfig.GetField("BackupDir")!.GetValue(null)!, "RegistryOperations");
        int count = Directory.GetFiles(backups, "*.registry.json").Length;
        set.Invoke(null, new object[] { path, false });
        using(var key = RegistryEx.GetRegistryKey(config))
            check(key == null && Directory.GetFiles(backups, "*.registry.json").Length == count, "disabling missing ShellNew configuration is a no-op");
        set.Invoke(null, new object[] { path, true });
        check((string?)Registry.GetValue(config, "BeforeSeparator", null) == "", "ShellNew separator enable uses guarded value write");
        using(var key = RegistryEx.GetRegistryKey(config, true)) key.SetValue("External", "keep");
        set.Invoke(null, new object[] { path, false });
        check(Registry.GetValue(config, "BeforeSeparator", null) == null && (string?)Registry.GetValue(config, "External", null) == "keep", "ShellNew separator disable preserves unrelated configuration");
        string record = Directory.GetFiles(backups, "*.registry.json").Single(file =>
        { var info = RegistryTreeOperations.InspectBackup(file); return info.Source == config && info.Operation == "DeleteValue"; });
        new RegistryTreeOperations(backups).RestoreValue(record);
        check((string?)Registry.GetValue(config, "BeforeSeparator", null) == "", "ShellNew separator deletion can be restored from value history");
        using(var key = RegistryEx.GetRegistryKey(config, true)) key.DeleteValue("External");
        set.Invoke(null, new object[] { path, false });
        using(var key = RegistryEx.GetRegistryKey(config)) check(key != null && key.ValueCount == 0, "empty ShellNew Config remains available for value restoration");
    }
}
