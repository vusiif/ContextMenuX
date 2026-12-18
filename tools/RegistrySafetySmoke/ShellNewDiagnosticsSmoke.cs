using ContextMenuX.Methods;
using Microsoft.Win32;
using System.Reflection;
using System.Windows.Forms;

internal static class ShellNewDiagnosticsSmoke
{
    internal static void Run(string root, string output, Action<bool, string> check)
    {
        string classes = root + @"\Diagnostics", extPath = classes + @"\.md", path = extPath + @"\ShellNew";
        string backup = Path.Combine(output, "diagnostic-backups");
        var ops = new RegistryTreeOperations(backup);
        object? Invoke(string name, params string[] args) => typeof(RegistryTreeOperations)
            .GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(ops, args);
        object? Field(object owner, string name) => owner.GetType().GetProperty(name)!.GetValue(owner);
        object Inspect() => Invoke("InspectShellNewName", extPath, path)!;
        Action<string>? Repair() => (Action<string>?)Field(Inspect(), "Repair");
        void Refuse(Action action)
        {
            try { action(); }
            catch(IOException) { return; }
            throw new InvalidOperationException("Expected ShellNew diagnosis to reject a stale or invalid change.");
        }

        using var ext = RegistryEx.GetRegistryKey(extPath, true, true);
        using var menu = ext.CreateSubKey("ShellNew");
        menu.SetValue("NullFile", "");
        menu.SetValue("IconPath", "imageres.dll,-2");
        using var type = RegistryEx.GetRegistryKey(classes + @"\Markdown Document", true, true);
        using(var open = type.CreateSubKey(@"shell\open\command")) open.SetValue("", "fixture");
        type.SetValue("", "");
        type.SetValue("FriendlyTypeName", "Markdown File");
        check(Repair() == null, "No default name repair without an extension association");
        ext.SetValue("", "Markdown Document");
        var info = Inspect();
        check(Field(info, "Suggestion") is "Markdown File" && (string?)Field(info, "Target") == type.Name
            && type.GetValue("") is "" && !Directory.Exists(backup), "Inspection is read-only and identifies the physical name target");
        var save = Repair()!;
        Refuse(() => save("@invalid"));
        Refuse(() => save("  "));
        ext.SetValue("", "Other");
        Refuse(() => save("Ignored"));
        ext.SetValue("", "Markdown Document");
        type.SetValue("FriendlyTypeName", "External");
        Refuse(() => save("Ignored"));
        check(!Directory.Exists(backup) && type.GetValue("") is "", "Invalid input, a changed association or a changed label blocks repair");
        type.SetValue("FriendlyTypeName", "Markdown File");
        save = Repair()!;
        type.SetValue("", "External");
        Refuse(() => save("Ignored"));
        check(Repair() == null && type.GetValue("") is "External", "An existing or newly edited default name is preserved");
        type.SetValue("", "");
        save = Repair()!;
        menu.SetValue("NullFile", "changed");
        Refuse(() => save("Ignored"));
        menu.SetValue("NullFile", "");
        Repair()!("Markdown File");
        check(type.GetValue("") is "Markdown File" && type.GetValue("FriendlyTypeName") is "Markdown File"
            && ext.GetValue("") is "Markdown Document" && menu.GetValue("NullFile") is "",
            "Compatibility repair only fills the empty type name");
        string NameChange(string? except = null) => Directory.GetFiles(backup, "*.registry.json")
            .Single(f => f != except && RegistryTreeOperations.InspectBackup(f).Operation == "SetValue");
        string receipt = NameChange();
        ops.RestoreValue(receipt);
        check(type.GetValue("") is "", "Single-value history restores the original empty name");
        type.DeleteValue("");
        type.SetValue("FriendlyTypeName", "@indirect,-2");
        check(Field(Inspect(), "Suggestion") is "", "Indirect resources are never copied as literal suggested names");
        Repair()!("Markdown");
        string second = NameChange(receipt);
        ops.RestoreValue(second);
        check(type.GetValue("") == null, "Restoring a missing name removes only the newly created value");
        save = Repair()!;
        using var disabled = ext.CreateSubKey("-ShellNew");
        disabled.SetValue("NullFile", "");
        disabled.SetValue("IconPath", "imageres.dll,-2");
        Refuse(() => save("Ignored"));
        var duplicate = Invoke("CompareShellNew", path)!;
        string report = (string)Field(duplicate, "Report")!;
        check(Repair() == null && report.Contains("相同") && report.Contains(menu.Name) && report.Contains(disabled.Name),
            "Duplicate registrations expose both paths and block name repair");
        var verify = (Action)Field(duplicate, "VerifyOther")!;
        verify();
        using(var config = disabled.CreateSubKey("Config")) config.SetValue("Test", 1);
        Refuse(verify);
        check(((string)Field(Invoke("CompareShellNew", path)!, "Report")!).Contains("数据不同"),
            "Comparison detects nested differences and protects the retained item");
        var item = typeof(RegistryEx).Assembly.GetType("ContextMenuX.Controls.ShellNewItem", true)!;
        using var row = (Control)Activator.CreateInstance(item, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null, new object?[] { null, path, false, "Fixture" }, null)!;
        try { item.GetProperty("ItemVisible")!.SetValue(row, false); throw new InvalidOperationException("Conflicting toggle accepted"); }
        catch(TargetInvocationException error) when(error.InnerException is IOException conflict)
        {
            check(conflict.Message.Contains(menu.Name) && conflict.Message.Contains(disabled.Name)
                && menu.GetValue("NullFile") is "" && disabled.GetValue("NullFile") is "",
                "A conflicting toggle reports both paths without modifying either registration");
        }
    }
}
