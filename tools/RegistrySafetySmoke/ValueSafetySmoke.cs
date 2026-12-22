using ContextMenuX.Methods;
using Microsoft.Win32;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Principal;

internal static class ValueSafetySmoke
{
    internal static void Run(string root, string output, Action<bool, string> check)
    {
        string path = root + @"\Values";
        using(var seed = RegistryEx.GetRegistryKey(path, true, true))
        {
            seed.SetValue("Unrelated", "keep");
            using var child = seed.CreateSubKey("UnrelatedChild");
            child.SetValue("Keep", 1);
        }
        var ops = new RegistryTreeOperations(Path.Combine(output, "value-backups"));
        ValueEditorSmoke.Run(root, output, check);
        OpenWithActionSmoke.Run(root, output, check);
        CheckBatchPreflight(root, output, check);
        object? Read(string target, string name) { using var key = RegistryEx.GetRegistryKey(target); return key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames); }
        void Expect<T>(Action action) where T : Exception
        {
            try { action(); }
            catch(T) { return; }
            throw new InvalidOperationException("Expected " + typeof(T).Name);
        }
        bool Same(object? left, object? right) => left is byte[] bytes && right is byte[] other ? bytes.SequenceEqual(other)
            : left is string[] text && right is string[] otherText ? text.SequenceEqual(otherText) : Equals(left, right);
        var cases = new (RegistryValueKind Kind, object Before, object After)[] {
            (RegistryValueKind.String, "原文字", "新文字"),
            (RegistryValueKind.ExpandString, @"%USERPROFILE%\old", @"%TEMP%\new"),
            (RegistryValueKind.DWord, int.MinValue, 123), (RegistryValueKind.QWord, long.MinValue, 9876543210123L),
            (RegistryValueKind.Binary, new byte[] { 0, 255 }, new byte[] { 1, 2 }),
            (RegistryValueKind.None, new byte[] { 9, 7 }, new byte[] { 3, 0 }),
            (RegistryValueKind.MultiString, new[] { "old", "中文" }, new[] { "new", "values" })
        };
        foreach(var item in cases)
        {
            string name = item.Kind.ToString();
            using(var seed = RegistryEx.GetRegistryKey(path, true)) seed.SetValue(name, item.Before, item.Kind);
            string backup = ops.SetValue(path, name, item.After, item.Kind);
            var info = RegistryTreeOperations.InspectBackup(backup);
            check(info.SnapshotKind == "Value" && info.HasOriginalValue && info.State == "Completed" && Same(Read(path, name), item.After), "Single-value write and v2 metadata: " + name);
            ops.RestoreValue(backup);
            using var restored = RegistryEx.GetRegistryKey(path);
            check(restored.GetValueKind(name) == item.Kind && Same(Read(path, name), item.Before), "Single-value restore preserves kind and raw data: " + name);
        }
        int countBefore = Directory.GetFiles(ops.BackupDirectory).Length;
        check(ops.SetValue(path, "String", "原文字") == null && Directory.GetFiles(ops.BackupDirectory).Length == countBefore, "Identical value writes do not create redundant snapshots");
        string created = path + @"\Created";
        string createBackup = ops.SetValue(created, null!, "default 中文");
        check((string?)Read(created, "") == "default 中文" && !RegistryTreeOperations.InspectBackup(createBackup).HasOriginalValue, "New key and default value are snapshotted as previously absent");
        ops.RestoreValue(createBackup);
        check(Read(created, "") == null, "Restoring a new value removes only that value and retains the key");
        Expect<InvalidOperationException>(() => ops.RestoreValueToNewKey(createBackup, path + @"\NoOriginal"));
        check(ops.DeleteValue(path + @"\Missing", "missing") == null, "Missing value delete is a no-op");
        Expect<IOException>(() => ops.DeleteValue(path, "missing", true));
        string deleted = ops.DeleteValue(path, "ExpandString");
        check(Read(path, "ExpandString") == null, "Delete value is verified");
        using(var seed = RegistryEx.GetRegistryKey(path, true)) seed.SetValue("Unrelated", "external sibling change");
        string undoDelete = ops.RestoreValue(deleted);
        check((string?)Read(path, "ExpandString") == @"%USERPROFILE%\old" && (string?)Read(path, "Unrelated") == "external sibling change", "Restore keeps raw expansion and external changes to unrelated values");
        ops.RestoreValue(undoDelete);
        check(Read(path, "ExpandString") == null, "Restoring an undo snapshot can reapply the single-value deletion");
        ops.RestoreValue(deleted);
        check(ops.RestoreValue(deleted) == null, "Repeated restore is a no-op when original value is already present");
        string conflict = ops.SetValue(path, "Conflict", "app result");
        using(var seed = RegistryEx.GetRegistryKey(path, true)) seed.SetValue("Conflict", "external result");
        Expect<IOException>(() => ops.RestoreValue(conflict));
        check((string?)Read(path, "Conflict") == "external result", "External change blocks restore without overwrite");
        string copyTarget = path + @"\RecoveredValue";
        ops.RestoreValueToNewKey(deleted, copyTarget);
        using(var key = RegistryEx.GetRegistryKey(copyTarget))
            check(key.ValueCount == 1 && key.SubKeyCount == 0 && key.GetValueKind("ExpandString") == RegistryValueKind.ExpandString, "New-target recovery contains only the saved value");
        Expect<IOException>(() => ops.RestoreValueToNewKey(deleted, copyTarget));
        Expect<InvalidOperationException>(() => ops.RestoreData(deleted, path + @"\NotATree"));
        Expect<InvalidOperationException>(() => new RegistryTreeOperations(ops.BackupDirectory, RegistryView.Registry32).RestoreValue(deleted));
        check(Read(path, "Unrelated") != null && Read(path + @"\UnrelatedChild", "Keep") != null, "Unrelated values and children survive all single-value operations");
        string blocker = Path.Combine(output, "value-backup-path-is-a-file");
        File.WriteAllText(blocker, "fixture");
        Expect<IOException>(() => new RegistryTreeOperations(blocker).SetValue(path, "Blocked", "no"));
        check(Read(path, "Blocked") == null, "Backup failure blocks single-value mutation");
        foreach(bool afterWrite in new[] { false, true })
        {
            var broken = new FailingValueOperations(Path.Combine(output, "value-fault-" + afterWrite), afterWrite);
            try { broken.SetValue(path, "Interrupted", "partial"); throw new InvalidOperationException("Fault was not injected."); }
            catch(RegistryOperationException error)
            {
                check(File.Exists(error.BackupPath) && RegistryTreeOperations.InspectBackup(error.BackupPath).State == "Failed", "Failure retains a valid single-value snapshot and failure status");
                ops.RestoreValue(error.BackupPath);
                check(Read(path, "Interrupted") == null, "Snapshot recovers the original value state after injected failure");
            }
        }
        Expect<InvalidDataException>(() => ops.SetValue(path, "BadUnicode", "\ud800"));
        Expect<ArgumentException>(() => ops.SetValue(path, "Bad\0Name", "data"));
        check(Read(path, "BadUnicode") == null, "Non-roundtrippable Unicode is rejected before mutation");
        RegistryEx.SetValue(path, "Wrapper", 55);
        RegistryEx.DeleteValue(path, "Wrapper");
        check(Read(path, "Wrapper") == null, "RegistryEx write/delete wrappers use the guarded service");
        string inferred = ops.SetValue(path, "LegacyLong", 1234567890123L);
        using(var key = RegistryEx.GetRegistryKey(path))
            check(key.GetValueKind("LegacyLong") == RegistryValueKind.String, "Default Int64 inference preserves Registry.SetValue string behavior");
    }

    private static void CheckBatchPreflight(string root, string output, Action<bool, string> check)
    {
        string firstPath = root + @"\DropEffectFirst";
        string secondPath = root + @"\DropEffectSecond";
        const string name = "DefaultDropEffect";
        using var first = RegistryEx.GetRegistryKey(firstPath, true, true);
        using var second = RegistryEx.GetRegistryKey(secondPath, true, true);
        first.SetValue(name, 1, RegistryValueKind.DWord);
        second.SetValue(name, 2, RegistryValueKind.DWord);
        var ops = new RegistryTreeOperations(Path.Combine(output, "drop-effect-backups"));
        var begin = typeof(RegistryTreeOperations).GetMethod("BeginValueEdit", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var save = typeof(RegistryTreeOperations).GetMethod("SaveEdits", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Array Prepare()
        {
            object Edit(string path)
            {
                var edit = begin.Invoke(ops, new object[] { path, name, true })!;
                return edit.GetType().GetMethod("Change", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(edit, new object[] { 4, RegistryValueKind.DWord })!;
            }
            object edit = Edit(firstPath);
            var batch = Array.CreateInstance(edit.GetType(), 2);
            batch.SetValue(edit, 0);
            batch.SetValue(Edit(secondPath), 1);
            return batch;
        }
        void Save(Array batch) => save.Invoke(ops, new object[] { batch });

        var pending = Prepare();
        string originalAcl = second.GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access);
        using var user = WindowsIdentity.GetCurrent();
        var denied = second.GetAccessControl();
        denied.AddAccessRule(new RegistryAccessRule(user.User!, RegistryRights.SetValue, AccessControlType.Deny));
        try
        {
            second.SetAccessControl(denied);
            try { Save(pending); throw new InvalidOperationException("The denied batch unexpectedly succeeded."); }
            catch(TargetInvocationException error) when(error.InnerException is UnauthorizedAccessException or System.Security.SecurityException) { }
            check(first.GetValue(name) is 1 && second.GetValue(name) is 2
                && (!Directory.Exists(ops.BackupDirectory) || Directory.GetFiles(ops.BackupDirectory).Length == 0),
                "A later unwritable drop-effect target is refused before the first mutation or backup");
        }
        finally
        {
            var restored = new RegistrySecurity();
            restored.SetSecurityDescriptorSddlForm(originalAcl, AccessControlSections.Access);
            second.SetAccessControl(restored);
        }
        second.SetValue(name, 0, RegistryValueKind.DWord);
        try { Save(pending); throw new InvalidOperationException("A stale drop-effect batch unexpectedly succeeded."); }
        catch(TargetInvocationException error) when(error.InnerException is IOException) { }
        check(first.GetValue(name) is 1 && second.GetValue(name) is 0,
            "A later externally changed drop-effect target is preserved before any mutation");
        Save(Prepare());
        check(first.GetValue(name) is 4 && second.GetValue(name) is 4,
            "A confirmed drop-effect batch updates all checked targets");
    }

    sealed class FailingValueOperations : RegistryTreeOperations
    {
        readonly bool afterWrite;
        internal FailingValueOperations(string backups, bool afterWrite) : base(backups) { this.afterWrite = afterWrite; }
        protected override void WriteSingleValue(RegistryKey key, string name, Value value)
        {
            if(afterWrite) base.WriteSingleValue(key, name, value);
            throw new IOException("Injected single-value failure.");
        }
    }
}
