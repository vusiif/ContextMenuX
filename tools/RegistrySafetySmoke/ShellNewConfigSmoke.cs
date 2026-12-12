using ContextMenuX.Methods;
using Microsoft.Win32;
using System.Reflection;

internal static class ShellNewConfigSmoke
{
    internal static void Run(string root, Action<bool, string> check)
    {
        Assembly assembly = typeof(RegistryTreeOperations).Assembly;
        Type itemType = assembly.GetType("ContextMenuX.Controls.ShellNewItem", true)!;
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        MethodInfo set = itemType.GetMethod("SetBeforeSeparator", flags)!;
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

        MethodInfo readText = itemType.GetMethod("TryReadInitialText", flags)!;
        MethodInfo saveText = itemType.GetMethod("SaveInitialText", flags)!;
        object?[] readArgs = { path, null };
        using var shellNew = RegistryEx.GetRegistryKey(path, true);
        check((bool)readText.Invoke(null, readArgs)! && readArgs[1] == null, "Missing ShellNew data can be initialized as text");
        saveText.Invoke(null, new object?[] { path, null, "original" });
        check((bool)readText.Invoke(null, readArgs)! && (string?)readArgs[1] == "original" &&
            shellNew.GetValueKind("Data") == RegistryValueKind.String, "ShellNew text data round-trips as REG_SZ");
        byte[] template = { 0, 255, 128, 1 };
        shellNew.SetValue("Data", template, RegistryValueKind.Binary);
        check(!(bool)readText.Invoke(null, readArgs)!, "Binary ShellNew templates do not offer text editing");
        try
        {
            saveText.Invoke(null, new object[] { path, "original", "replacement" });
            throw new InvalidOperationException("Expected stale text edit rejection");
        }
        catch(TargetInvocationException error) when(error.InnerException is IOException) { }
        MethodInfo guardedWrite = typeof(RegistryEx).GetMethod("SetShellNewText", flags)!;
        try
        {
            guardedWrite.Invoke(null, new object[] { path, "original", "replacement" });
            throw new InvalidOperationException("Expected stale backend write rejection");
        }
        catch(TargetInvocationException error) when(error.InnerException is IOException) { }
        check(shellNew.GetValueKind("Data") == RegistryValueKind.Binary && ((byte[])shellNew.GetValue("Data")!).SequenceEqual(template),
            "Both the editor and the guarded backend refuse to replace a binary template with text");
    }
}
