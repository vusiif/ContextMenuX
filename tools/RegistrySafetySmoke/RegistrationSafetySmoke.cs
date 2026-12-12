using ContextMenuX.Methods;
using Microsoft.Win32;
using System.Reflection;

internal static class RegistrationSafetySmoke
{
    internal static void Run(string root, string output, Action<bool, string> check)
    {
        string backups = Path.Combine(output, "registration-backups");
        var ops = new RegistryTreeOperations(backups);
        bool Exists(string path) { using var key = RegistryEx.GetRegistryKey(path); return key != null; }
        void Reject<T>(Action action) where T : Exception
        { try { action(); } catch(T) { return; } throw new InvalidOperationException("Expected " + typeof(T).Name); }
        string extension = root + @"\Extension";
        using(var key = RegistryEx.GetRegistryKey(extension, true, true)) key.SetValue("", "Fixture.Type");
        string created = ops.CreateShellNew(extension, "Ignored.Type", null!);
        check((string?)Registry.GetValue(extension + @"\ShellNew", "NullFile", null) == "", "ShellNew without template records NullFile");
        check((string?)Registry.GetValue(extension, "", null) == "Fixture.Type" && Directory.GetFiles(backups, "*.registry.json").Length == 1,
            "Existing association remains unchanged and needs no extra value record");
        Reject<IOException>(() => ops.CreateShellNew(extension, "Other.Type", new byte[] { 9 }));
        check(Registry.GetValue(extension + @"\ShellNew", "Data", null) == null, "Existing ShellNew target is never overwritten");
        ops.UndoCreation(created);
        check(!Exists(extension + @"\ShellNew") && (string?)Registry.GetValue(extension, "", null) == "Fixture.Type", "ShellNew undo preserves extension association");
        using(var key = RegistryEx.GetRegistryKey(extension + @"\-ShellNew", true, true)) key.SetValue("NullFile", "");
        Reject<IOException>(() => ops.CreateShellNew(extension, "Other.Type", null!));
        check(Exists(extension + @"\-ShellNew") && !Exists(extension + @"\ShellNew"), "Disabled ShellNew registration is preserved");

        string missing = root + @"\MissingDefault";
        using(var key = RegistryEx.GetRegistryKey(missing, true, true)) key.SetValue("Other", 42);
        byte[] template = { 0, 1, 128, 255 };
        string binary = ops.CreateShellNew(missing, "Fallback.Type", template);
        using(var key = RegistryEx.GetRegistryKey(missing + @"\ShellNew"))
            check(key.GetValueKind("Data") == RegistryValueKind.Binary && ((byte[])key.GetValue("Data")!).SequenceEqual(template), "ShellNew template bytes and binary kind are preserved");
        string valueRecord = Directory.GetFiles(backups, "*.registry.json").First(file =>
        { var info = RegistryTreeOperations.InspectBackup(file); return info.Source == missing && info.SnapshotKind == "Value"; });
        check((string?)Registry.GetValue(missing, "", null) == "Fallback.Type", "Missing default association gets a separate guarded value record");
        ops.UndoCreation(binary);
        ops.RestoreValue(valueRecord);
        check(!Exists(missing + @"\ShellNew") && Registry.GetValue(missing, "", null) == null && (int?)Registry.GetValue(missing, "Other", null) == 42,
            "Separate ShellNew and association undo preserve unrelated extension data");
        Reject<ArgumentException>(() => ops.CreateShellNew(missing, "", null!));
        check(!Exists(missing + @"\ShellNew") && Registry.GetValue(missing, "", null) == null, "Invalid fallback association changes nothing");
        Reject<IOException>(() => ops.CreateShellNew(root + @"\MissingExtension", "Type", null!));
        check(!Exists(root + @"\MissingExtension"), "Missing extension is not silently registered");

        Reject<IOException>(() => new RefusedRoot(backups).CreateShellNew(missing, "Refused.Type", null!));
        check(Registry.GetValue(missing, "", null) == null && !Exists(missing + @"\ShellNew"),
            "Refused ShellNew creation restores an unchanged fallback association");
        var conflict = new RefusedRoot(backups, () => Registry.SetValue(missing, "", "Externally.Edited"));
        Reject<IOException>(() => conflict.CreateShellNew(missing, "Refused.Type", null!));
        check((string?)Registry.GetValue(missing, "", null) == "Externally.Edited" && !Exists(missing + @"\ShellNew"),
            "Failed ShellNew creation preserves an externally edited association");
        using(var key = RegistryEx.GetRegistryKey(missing, true)) key.DeleteValue("");

        string blocker = Path.Combine(output, "registration-backup-blocker");
        File.WriteAllText(blocker, "fixture");
        Reject<IOException>(() => new RegistryTreeOperations(blocker).CreateShellNew(missing, "Type", null!));
        check(Registry.GetValue(missing, "", null) == null && !Exists(missing + @"\ShellNew"), "Association backup failure blocks both writes");
        string failed = root + @"\InterruptedRegistration";
        using(var key = RegistryEx.GetRegistryKey(failed, true, true)) { }
        Reject<IOException>(() => new InterruptedCreation(backups).CreateShellNew(failed, "Partial.Type", null!));
        string partial = Directory.GetFiles(backups, "*.registry.json").First(file =>
        { var info = RegistryTreeOperations.InspectBackup(file); return info.Source == failed + @"\ShellNew" && info.SnapshotKind == "CreatedTree"; });
        check((string?)Registry.GetValue(failed, "", null) == "Partial.Type" && Exists(failed + @"\ShellNew") && !RegistryTreeOperations.CanUndoCreation(partial),
            "Interrupted ShellNew preserves separate association history and partial tree without automatic undo");

        // Invoke the same backend used by NewOpenWithForm, redirected to the dedicated test hive.
        Type dialog = typeof(RegistryTreeOperations).Assembly.GetType("ContextMenuX.Controls.NewOpenWithDialog", true)!;
        MethodInfo register = dialog.GetMethod("CreateRegistration", BindingFlags.Static | BindingFlags.NonPublic)!;
        string app = root + @"\Applications\中文 tool.exe";
        string command = "\"C:\\Tools\\中文 tool.exe\" /one /two \"%1\"";
        string commandPath = (string)register.Invoke(null, new object[] { app, "中文 App", command })!;
        check(commandPath == app + @"\shell\open\command" && (string?)Registry.GetValue(commandPath, "", null) == command
            && (string?)Registry.GetValue(app, "FriendlyAppName", null) == "中文 App", "Actual OpenWith registration backend preserves name, full command and returned path");
        try { register.Invoke(null, new object[] { app, "Overwrite", "other.exe" }); throw new InvalidOperationException("Expected existing app rejection"); }
        catch(TargetInvocationException error) when(error.InnerException is IOException) { }
        check((string?)Registry.GetValue(commandPath, "", null) == command, "OpenWith backend refuses an existing application tree");
        Type config = typeof(RegistryTreeOperations).Assembly.GetType("ContextMenuX.Methods.AppConfig", true)!;
        string appBackups = Path.Combine((string)config.GetField("BackupDir")!.GetValue(null)!, "RegistryOperations");
        string appRecord = Directory.GetFiles(appBackups, "*.registry.json").First(file => RegistryTreeOperations.InspectBackup(file).Source == app);
        new RegistryTreeOperations(appBackups).UndoCreation(appRecord);
        check(!Exists(app), "OpenWith registration can be undone using the complete creation receipt");
    }

    sealed class InterruptedCreation : RegistryTreeOperations
    {
        internal InterruptedCreation(string backups) : base(backups) { }
        protected override void WriteTree(RegistryKey target, Tree tree) { target.SetValue("Partial", "preserved"); throw new IOException("Injected registration interruption"); }
    }
}
