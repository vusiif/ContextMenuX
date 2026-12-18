using ContextMenuX.Methods;
using Microsoft.Win32;
using System.Reflection;
using System.Windows.Forms;

internal static class SubmenuOrderSmoke
{
    internal static void Run(string root, string output, Action<bool, string> check)
    {
        string parent = root + @"\SwapSubmenus";
        string first = parent + @"\01", second = parent + @"\02";
        using(var a = RegistryEx.GetRegistryKey(first, true, true)) a.SetValue("", "first");
        using(var b = RegistryEx.GetRegistryKey(second, true, true)) b.SetValue("", "second");
        var swap = typeof(RegistryTreeOperations).GetMethod("SwapSubmenus", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var directory = Path.Combine(output, "swap-backups");
        var stamp = typeof(RegistryEx).GetMethod("RegistrationStamp", BindingFlags.Static | BindingFlags.NonPublic)!;
        object[] Arguments() => new object[] { first, second,
            stamp.Invoke(null, new object[] { first })!, stamp.Invoke(null, new object[] { second })! };
        var original = Arguments();
        using var key = RegistryEx.GetRegistryKey(parent, true);
        bool interrupted = false;
        try { swap.Invoke(new Interruption(directory, second), original); }
        catch(TargetInvocationException error) when(error.InnerException is IOException) { interrupted = true; }
        check(interrupted && key.SubKeyCount == 2 && Registry.GetValue(first, "", null) is "first"
            && Registry.GetValue(second, "", null) is "changed", "Submenu swap restores a staged entry and preserves an external change");
        bool refused = false;
        try { swap.Invoke(new RegistryTreeOperations(directory), original); }
        catch(TargetInvocationException error) when(error.InnerException is IOException) { refused = true; }
        check(refused && key.SubKeyCount == 2, "A stale row cannot reorder a changed submenu");
        swap.Invoke(new RegistryTreeOperations(directory), Arguments());
        check(key.SubKeyCount == 2 && Registry.GetValue(first, "", null) is "changed"
            && Registry.GetValue(second, "", null) is "first", "Submenu swap leaves exactly the two exchanged entries");

        key.SetValue("SubCommands", "MissingA;MissingB", RegistryValueKind.ExpandString);
        var type = typeof(RegistryEx).Assembly.GetType("ContextMenuX.Controls.ShellSubMenuDialog+PulicMultiItemsList", true)!;
        using var list = (Control)Activator.CreateInstance(type, true)!;
        type.GetProperty("ParentPath")!.SetValue(list, parent);
        type.GetMethod("LoadItems")!.Invoke(list, null);
        var firstRow = list.Controls[1];
        type.GetMethod("MoveItem", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(list, new object[] { firstRow, false });
        check(key.GetValue("SubCommands") is "MissingB;MissingA" && key.GetValueKind("SubCommands") == RegistryValueKind.ExpandString
            && list.Controls[2] == firstRow, "Public submenu sorting preserves value kind and updates the row order");
        type.GetMethod("DeleteItem", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(list, new object[] { firstRow });
        check(key.GetValue("SubCommands") is "MissingB" && firstRow.IsDisposed && list.Controls.Count == 2,
            "Public submenu removal updates the baseline after a successful reorder");
    }

    private sealed class Interruption(string directory, string second) : RegistryTreeOperations(directory)
    {
        bool changed;
        protected override void DeleteCore(string path)
        {
            base.DeleteCore(path);
            if(changed) return;
            changed = true;
            using var key = RegistryEx.GetRegistryKey(second, true);
            key.SetValue("", "changed");
        }
    }
}
