using ContextMenuX.Methods;
using Microsoft.Win32;
using System.Reflection;
using System.Windows.Forms;

internal static class ShellVisibilitySmoke
{
    internal static void Run(string root, string output, Action<bool, string> check)
    {
        string path = root + @"\Visibility";
        using var key = RegistryEx.GetRegistryKey(path, true, true);
        key.SetValue("MUIVerb", "Visibility");
        Type itemType = typeof(RegistryEx).Assembly.GetType("ContextMenuX.Controls.ShellItem", true)!;
        using var row = (Control)Activator.CreateInstance(itemType, path)!;
        PropertyInfo visible = itemType.GetProperty("ItemVisible")!;
        const string flags = "CommandFlags", velocity = "HideBasedOnVelocityId";
        const int hiddenId = 0x639bc8;
        void Reject(Action action)
        {
            try { action(); }
            catch(TargetInvocationException error) when(error.InnerException is IOException) { return; }
            throw new InvalidOperationException("Expected a visibility update failure");
        }

        key.SetValue(flags, 0x28);
        key.SetValue(velocity, 123);
        check(visible.GetValue(row) is false, "Shell flags: combined hidden bit detected");
        visible.SetValue(row, true);
        check(key.GetValue(flags) is 0x20 && key.GetValueKind(flags) == RegistryValueKind.DWord
            && key.GetValue(velocity) is 123 && visible.GetValue(row) is true, "Shell flags: only the hidden bit is cleared");
        visible.SetValue(row, false);
        check(key.GetValue(velocity) is 123 && key.GetValue("LegacyDisable") != null
            && visible.GetValue(row) is false, "Shell flags: ordinary hide preserves an unrelated velocity ID");
        visible.SetValue(row, true);
        check(key.GetValue(flags) is 0x20 && key.GetValue(velocity) is 123, "Shell flags: round trip preserves unrelated values");
        key.SetValue(flags, int.MinValue | 8);
        check(visible.GetValue(row) is false, "Shell flags: signed DWORD still detects bit 3");
        visible.SetValue(row, true);
        check(key.GetValue(flags) is int.MinValue, "Shell flags: high bit preserved");
        key.SetValue(flags, 8);
        visible.SetValue(row, true);
        check(key.GetValue(flags) == null, "Shell flags: lone hidden flag removed");

        key.SetValue(flags, "custom");
        key.SetValue("LegacyDisable", "");
        key.SetValue(velocity, hiddenId);
        Reject(() => visible.SetValue(row, true));
        check(key.GetValue(flags) is "custom" && key.GetValue("LegacyDisable") != null
            && key.GetValue(velocity) is hiddenId, "Shell flags: malformed type blocks all changes");
        key.DeleteValue(flags);
        key.SetValue("LegacyDisable", "third party");
        Reject(() => visible.SetValue(row, true));
        check(key.GetValue("LegacyDisable") is "third party" && key.GetValue(velocity) is hiddenId,
            "Shell flags: custom marker content preserved");
        key.SetValue("LegacyDisable", "");
        key.SetValue(flags, 0x28);
        var showDisabled = itemType.GetProperty("ShowAsDisabledIfHidden", BindingFlags.NonPublic | BindingFlags.Instance)!;
        showDisabled.SetValue(row, true);
        check(key.GetValue("ShowAsDisabledIfHidden") != null && key.GetValue("LegacyDisable") == null
            && key.GetValue(flags) is 0x20 && key.GetValue(velocity) is hiddenId && visible.GetValue(row) is false,
            "Shell flags: disabled display mode preserves remaining bits");
        visible.SetValue(row, true);
        key.SetValue(velocity, 99);
        Reject(() => visible.SetValue(row, false));
        check(key.GetValue(velocity) is 99 && visible.GetValue(row) is true,
            "Shell flags: disabled display mode refuses to replace another velocity ID");

        string parent = root + @"\PrivateSubmenu";
        string children = parent + @"\shell\";
        using(var separator = RegistryEx.GetRegistryKey(children + "Separator", true, true)) separator.SetValue(flags, 8);
        using var child = RegistryEx.GetRegistryKey(children + "Composite", true, true);
        child.SetValue(flags, 0x28);
        using(var command = RegistryEx.GetRegistryKey(children + @"Verb\command", true, true)) command.SetValue("", "notepad.exe");
        using(var verb = RegistryEx.GetRegistryKey(children + "Verb", true)) verb.SetValue(flags, 8);
        Type listType = itemType.Assembly.GetType("ContextMenuX.Controls.ShellSubMenuDialog+PrivateMultiItemsList", true)!;
        using var list = (Control)Activator.CreateInstance(listType, true)!;
        listType.GetProperty("ParentPath")!.SetValue(list, parent);
        listType.GetMethod("LoadItems")!.Invoke(list, null);
        var rows = list.Controls.Cast<Control>().ToArray();
        check(rows.Count(r => r.GetType().Name == "SeparatorItem") == 1 && rows.Count(itemType.IsInstanceOfType) == 2,
            "Shell flags: only a standalone separator is classified as a separator");
        Control sub = rows.Single(r => itemType.IsInstanceOfType(r)
            && (string?)itemType.GetProperty("RegPath")!.GetValue(r) == children + "Composite");
        child.SetValue("LegacyDisable", "keep");
        child.SetValue("ProgrammaticAccessOnly", "keep");
        visible.SetValue(sub, false);
        check(child.GetValue(velocity) is hiddenId && visible.GetValue(sub) is false, "Shell flags: hide submenu using velocity only");
        visible.SetValue(sub, true);
        check(child.GetValue(flags) is 0x28 && child.GetValue("LegacyDisable") is "keep"
            && child.GetValue("ProgrammaticAccessOnly") is "keep" && visible.GetValue(sub) is true,
            "Shell flags: submenu round trip preserves all parent-only markers");
        child.SetValue(velocity, 1234);
        Reject(() => visible.SetValue(sub, false));
        check(child.GetValue(velocity) is 1234, "Shell flags: submenu refuses an existing velocity ID");

        var setter = typeof(RegistryTreeOperations).GetMethod("SetShellVisibility", BindingFlags.Instance | BindingFlags.NonPublic)!;
        string failed = root + @"\FailedVisibility";
        using var other = RegistryEx.GetRegistryKey(failed, true, true);
        var ops = new InterruptVisibility(Path.Combine(output, "visibility-backups"));
        void Hide() => setter.Invoke(ops, new object?[] { failed, false, false, false, null });
        Reject(Hide);
        check(other.ValueCount == 0, "Shell flags: completed writes rolled back after a later failure");
        ops.ExternalChange = true;
        Reject(Hide);
        check(other.GetValue(velocity) is 987 && other.GetValue("LegacyDisable") == null,
            "Shell flags: rollback refuses to overwrite an intervening change");
    }

    private sealed class InterruptVisibility(string directory) : RegistryTreeOperations(directory)
    {
        internal bool ExternalChange { get; set; }
        protected override void WriteSingleValue(RegistryKey key, string name, Value value)
        {
            if(name == "LegacyDisable")
            {
                if(ExternalChange) key.SetValue("HideBasedOnVelocityId", 987);
                throw new IOException("Simulated second write failure.");
            }
            base.WriteSingleValue(key, name, value);
        }
    }
}
