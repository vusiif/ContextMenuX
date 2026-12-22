using ContextMenuX.Methods;
using Microsoft.Win32;
using System.Reflection;

internal static class MergedSourceSmoke
{
    // Both simulated hives stay under the HKCU test root, so no machine registration is written.
    internal static void Run(string root, string output, Action<bool, string> check)
    {
        string user = root + @"\MergedUser\", machine = root + @"\MergedMachine\";
        var ops = new MergedOperations(Path.Combine(output, "merged-backups"), user, machine);
        string name = "ContextMenuX.Tests.Merged-" + Guid.NewGuid().ToString("N");
        string logical = @"HKEY_CLASSES_ROOT\" + name;
        using var userKey = RegistryEx.GetRegistryKey(user + name, true, true);
        using var machineKey = RegistryEx.GetRegistryKey(machine + name, true, true);
        userKey.SetValue("Shared", "user");
        machineKey.SetValue("Shared", "machine");
        machineKey.SetValue("MachineOnly", "machine");

        ops.SetValue(logical, "shared", "edited");
        check(userKey.GetValue("Shared") is "edited" && machineKey.GetValue("Shared") is "machine",
            "A value in both HKCR sources is edited where Windows reads it, on the user side");
        string backup = ops.SetValue(logical, "MachineOnly", "edited");
        check(machineKey.GetValue("MachineOnly") is "edited" && userKey.GetValue("MachineOnly") == null
            && RegistryTreeOperations.InspectBackup(backup).Source.StartsWith(machine, StringComparison.OrdinalIgnoreCase),
            "A value defined only by the machine source is edited and recorded there");
        ops.RestoreValue(backup);
        check(machineKey.GetValue("MachineOnly") is "machine", "History restores a value edited in the machine source");
        ops.SetValue(logical, "New", 1);
        ops.SetValue(logical + @"\shellex\Handler", "", "{fixture}");
        using(var handler = userKey.OpenSubKey(@"shellex\Handler"))
            check(userKey.GetValue("New") is 1 && machineKey.GetValue("New") == null
                && handler?.GetValue("") is "{fixture}" && machineKey.SubKeyCount == 0,
                "New values and subkeys below a doubly registered key go to the user source");

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        MethodInfo begin = typeof(RegistryTreeOperations).GetMethod("BeginValueEdit", flags)!;
        MethodInfo save = typeof(RegistryTreeOperations).GetMethod("SaveEdits", flags)!;
        object Edit(string value) => begin.Invoke(ops, new object[] { logical, value, true })!;
        void Save(params (object Edit, object? Data)[] edits)
        {
            Type change = typeof(RegistryTreeOperations).GetNestedType("ValueChange", BindingFlags.NonPublic)!;
            Array changes = Array.CreateInstance(change, edits.Length);
            for(int i = 0; i < edits.Length; i++)
                changes.SetValue(edits[i].Edit.GetType().GetMethod("Change", flags)!
                    .Invoke(edits[i].Edit, new[] { edits[i].Data, RegistryValueKind.String }), i);
            save.Invoke(ops, new object[] { changes });
        }
        Save((Edit("Shared"), "batch user"), (Edit("MachineOnly"), "batch machine"));
        check(userKey.GetValue("Shared") is "batch user" && machineKey.GetValue("MachineOnly") is "batch machine"
            && machineKey.GetValue("Shared") is "machine", "One batch keeps each value bound to its own source");
        object pending = Edit("MachineOnly");
        userKey.SetValue("MachineOnly", "external");
        bool refused = false;
        try { Save((pending, "stale")); }
        catch(TargetInvocationException error) when(error.InnerException is IOException) { refused = true; }
        check(refused && userKey.GetValue("MachineOnly") is "external" && machineKey.GetValue("MachineOnly") is "batch machine",
            "A pending edit is refused when another source takes over the value");
        Save((Edit("MachineOnly"), null));
        check(userKey.GetValue("MachineOnly") == null && machineKey.GetValue("MachineOnly") is "batch machine",
            "Deleting a user value leaves the machine value in place");

        refused = false;
        try { ops.Copy(logical, root + @"\MergedCopy"); }
        catch(InvalidOperationException) { refused = true; }
        using var copy = RegistryEx.GetRegistryKey(root + @"\MergedCopy");
        check(refused && copy == null, "Whole-tree operations still refuse a doubly registered key");
    }

    private sealed class MergedOperations(string directory, string user, string machine) : RegistryTreeOperations(directory)
    {
        protected override (string User, string Machine) ClassesSources(string subPath) => (user + subPath, machine + subPath);
    }
}
