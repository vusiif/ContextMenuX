using ContextMenuX.Controls;
using ContextMenuX.Methods;
using Microsoft.Win32;
using System.Reflection;
using System.Windows.Forms;

internal static class DeleteConfirmationSmoke
{
    internal static void Run(string root, string output, Action<bool, string> check)
    {
        const BindingFlags hidden = BindingFlags.Static | BindingFlags.NonPublic;
        var assembly = typeof(RegistryEx).Assembly;
        var confirm = assembly.GetType("ContextMenuX.Controls.Interfaces.DeleteMeMenuItem", true)!
            .GetMethod("TryDeleteRegistry", hidden)!;
        string path = root + @"\CommandStore\Verb";
        using var key = RegistryEx.GetRegistryKey(path, true, true);
        key.SetValue("MUIVerb", "Original");
        using var list = new MyList();
        using var row = (Control)Activator.CreateInstance(assembly.GetType("ContextMenuX.Controls.StoreShellItem", true)!,
            path, true, false)!;
        list.Controls.Add(row);
        int prompts = 0;
        bool Attempt(Func<string, bool> answer) => (bool)confirm.Invoke(null, new object[] { row, answer })!;
        bool cancelled = !Attempt(_ => ++prompts == 1);
        check(cancelled && prompts == 2 && !row.IsDisposed && row.Parent == list && key.GetValue("MUIVerb") is "Original",
            "Store cancellation preserves the registration and the selected row");
        void Reject(Action action)
        {
            try { action(); }
            catch(TargetInvocationException ex) when(ex.InnerException is IOException) { return; }
            catch(IOException) { return; }
            throw new InvalidOperationException("Expected stale deletion to be refused");
        }
        key.SetValue("MUIVerb", "Replacement");
        Reject(() => Attempt(_ => throw new InvalidOperationException("Prompted for a stale row")));
        check(key.GetValue("MUIVerb") is "Replacement", "Stale menu row cannot delete a replacement registration");
        var operations = new RegistryTreeOperations(Path.Combine(output, "confirmed-delete"));
        var prepare = typeof(RegistryTreeOperations).GetMethod("PrepareDeletion", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Action Prepare() => (Action)prepare.Invoke(operations, new object?[] {path, null, null, false, null})!;
        var deletion = Prepare();
        using(var child = key.CreateSubKey("External")) child.SetValue("", "keep");
        Reject(deletion);
        check(Registry.GetValue(path + @"\External", "", null) is "keep", "New child during confirmation blocks recursive deletion");
        var deleteCurrent = Prepare();
        deleteCurrent();
        check(Registry.GetValue(path, "MUIVerb", null) == null, "Unchanged confirmed registration can be deleted");

        Guid guid = Guid.NewGuid();
        string handler = root + @"\Handler\ContextMenuHandlers\" + guid.ToString("B");
        using var registration = RegistryEx.GetRegistryKey(handler, true, true);
        registration.SetValue("", guid.ToString("B"));
        var handlerType = assembly.GetType("ContextMenuX.Controls.ShellExItem", true)!;
        using var extension = (Control)Activator.CreateInstance(handlerType, guid, handler)!;
        registration.DeleteValue("");
        Reject(() => handlerType.GetMethod("DeleteMe")!.Invoke(extension, null));
        Reject(() => handlerType.GetProperty("ItemVisible")!.SetValue(extension, false));
        using var surviving = RegistryEx.GetRegistryKey(handler);
        check(surviving != null, "GUID key fallback cannot replace a default-value handler identity");

        string machine = root + @"\DeleteBlockedMachine", user = root + @"\DeleteBlockedUser";
        using var first = RegistryEx.GetRegistryKey(machine, true, true);
        using var second = RegistryEx.GetRegistryKey(user, true, true);
        string name = guid.ToString("B");
        first.SetValue(name, "machine");
        second.SetValue(name, "user");
        var unblock = (Action)typeof(RegistryTreeOperations).GetMethod("PrepareUnblock", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(operations, new object[] { machine, user, name })!;
        second.SetValue(name, "new user value");
        Reject(unblock);
        check(first.GetValue(name) is "machine" && second.GetValue(name) is "new user value",
            "GUID removal rolls back the first value on a second value conflict");

        var uwpType = assembly.GetType("ContextMenuX.Controls.UwpModeItem", true)!;
        using var missing = (Control)Activator.CreateInstance(uwpType, "TestMissing." + guid.ToString("N"), guid)!;
        typeof(ToolStripDropDown).GetMethod("OnOpening", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(missing.ContextMenuStrip, new object[] { new System.ComponentModel.CancelEventArgs() });
        var deleteButton = (ToolStripMenuItem)uwpType.GetProperty("TsiDeleteMe")!.GetValue(missing)!;
        check(!deleteButton.Enabled, "A missing UWP registration opens safely with deletion disabled");
    }
}
