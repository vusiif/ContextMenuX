using ContextMenuX.Methods;
using Microsoft.Win32;
using System.Windows.Forms;

internal static class GuidBlockSmoke
{
    internal static void Run(string root, string output, Action<bool, string> check)
    {
        var assembly = typeof(RegistryTreeOperations).Assembly;
        var listType = assembly.GetType("ContextMenuX.Controls.GuidBlockedList", true)!;
        var itemType = assembly.GetType("ContextMenuX.Controls.UwpModeItem", true)!;
        var paths = (string[])listType.GetField("BlockedPaths")!.GetValue(null)!;
        var original = paths.ToArray();
        var id = Guid.NewGuid();
        string name = id.ToString("B");
        string machine = root + @"\MachineBlocked", user = root + @"\UserBlocked";
        using var first = RegistryEx.GetRegistryKey(machine, true, true);
        using var second = RegistryEx.GetRegistryKey(user, true, true);
        var ops = new RegistryTreeOperations(Path.Combine(output, "guid-block-backups"));
        try
        {
            paths[0] = machine;
            paths[1] = user;
            first.SetValue(name, "Existing description");
            ops.SetExtensionBlocked(machine, user, name, true);
            check((string?)first.GetValue(name) == "Existing description" && (string?)second.GetValue(name) == "",
                "Blocking an extension preserves an existing description");

            using var list = (Control)Activator.CreateInstance(listType, true)!;
            listType.GetMethod("LoadItems")!.Invoke(list, null);
            check(list.Controls.Count == 2, "Machine and user blocks produce one GUID row plus the add button");

            using var item = (Control)Activator.CreateInstance(itemType, "ContextMenuX.Tests." + id.ToString("N"), id)!;
            var visible = itemType.GetProperty("ItemVisible")!;
            check(visible.GetValue(item) is false, "UWP row reads blocked state from the redirected fixtures");
            visible.SetValue(item, true);
            check(first.GetValue(name) == null && second.GetValue(name) == null && visible.GetValue(item) is true,
                "UWP re-enable removes both fixture values");
            visible.SetValue(item, false);
            check(first.GetValue(name) != null && second.GetValue(name) != null, "UWP disable sets both fixture values");

            var refused = new RefuseSecondWrite(Path.Combine(output, "guid-refused"), user);
            try { refused.SetExtensionBlocked(machine, user, name, false); throw new InvalidOperationException("Expected refusal"); }
            catch(RegistryOperationException) { }
            check(first.GetValue(name) != null && second.GetValue(name) != null,
                "Failure on the second GUID change compensates the first");

            var interrupted = new RefuseSecondWrite(Path.Combine(output, "guid-interrupted"), user, afterWrite: true);
            try { interrupted.SetExtensionBlocked(machine, user, name, false); throw new InvalidOperationException("Expected interruption"); }
            catch(RegistryOperationException error)
            {
                var record = RegistryTreeOperations.InspectBackup(error.BackupPath);
                check(error.InnerException is RegistryOperationException nested && nested.BackupPath == error.BackupPath &&
                    record.Source == user && record.State == "Failed" && error.Message.Contains(user),
                    "An interrupted second GUID write reports the affected path and retains its failed receipt");
                check(first.GetValue(name) != null && second.GetValue(name) == null,
                    "Only the verified first change is compensated when the second write may already have occurred");
                interrupted.RestoreValue(error.BackupPath);
                check(second.GetValue(name) != null, "The second GUID value remains recoverable from history");
            }
        }
        finally { original.CopyTo(paths, 0); }
    }

    private sealed class RefuseSecondWrite(string backups, string path, bool afterWrite = false) : RegistryTreeOperations(backups)
    {
        protected override void WriteSingleValue(RegistryKey key, string name, Value value)
        {
            if(value == null && key.Name.Equals(path, StringComparison.OrdinalIgnoreCase))
            {
                if(afterWrite) base.WriteSingleValue(key, name, value);
                throw new IOException("Injected second path failure");
            }
            base.WriteSingleValue(key, name, value);
        }
    }
}
