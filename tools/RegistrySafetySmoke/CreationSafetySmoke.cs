using ContextMenuX.Methods;
using Microsoft.Win32;
using System.Reflection;
using System.Windows.Forms;

internal static class CreationSafetySmoke
{
    internal static void Run(string root, string output, Action<bool, string> check)
    {
        var ops = new RegistryTreeOperations(Path.Combine(output, "creation-backups"));
        string path = root + @"\CreatedMenu";
        string command = "\"notepad.exe\" /a /b \"%1\"";
        void Reject<T>(Action action) where T : Exception
        { try { action(); } catch(T) { return; } throw new InvalidOperationException("Expected " + typeof(T).Name); }
        bool Exists(string keyPath) { using var key = RegistryEx.GetRegistryKey(keyPath); return key != null; }
        string created = ops.CreateTree(path, RegistryTreeOperations.CreateMenuPlan("中文 Menu", command, false));
        using(var key = RegistryEx.GetRegistryKey(path))
        using(var commandKey = key.OpenSubKey("command"))
            check((string?)key.GetValue("MUIVerb") == "中文 Menu" && (string?)commandKey?.GetValue("") == command, "Creation stores caption and exact command template");
        var info = RegistryTreeOperations.InspectBackup(created);
        check(info.SnapshotKind == "CreatedTree" && info.State == "Completed" && RegistryTreeOperations.CanUndoCreation(created), "Creation plan and checked completion receipt are available");
        Reject<IOException>(() => ops.CreateTree(path, RegistryTreeOperations.CreateMenuPlan("overwrite", "other.exe", false)));
        check((string?)Registry.GetValue(path, "MUIVerb", null) == "中文 Menu", "Existing creation target is never overwritten");
        string undo = ops.UndoCreation(created);
        check(!Exists(path) && RegistryTreeOperations.InspectBackup(undo).Operation == "Delete", "Undo creation removes verified new tree and snapshots removal");
        check(ops.UndoCreation(created) == null, "Repeated creation undo is a no-op");
        ops.RestoreData(undo, path);
        check(Exists(path), "Undo-removal snapshot can restore the created menu into an absent original target");
        using(var key = RegistryEx.GetRegistryKey(path, true)) key.SetValue("External", "keep");
        Reject<IOException>(() => ops.UndoCreation(created));
        check((string?)Registry.GetValue(path, "External", null) == "keep", "External changes prevent creation undo");
        string submenu = root + @"\CreatedSubmenu";
        string submenuBackup = ops.CreateTree(submenu, RegistryTreeOperations.CreateMenuPlan("Submenu", null!, true));
        using(var key = RegistryEx.GetRegistryKey(submenu))
            check((string?)key.GetValue("SubCommands") == "" && key.OpenSubKey("command") == null, "New submenu plan retains SubCommands representation");
        File.AppendAllText(submenuBackup + ".created.json", " ");
        Reject<InvalidDataException>(() => ops.UndoCreation(submenuBackup));
        check(Exists(submenu) && !RegistryTreeOperations.CanUndoCreation(submenuBackup), "Damaged completion receipt prevents deletion");
        string failedPath = root + @"\PartialCreation";
        string failureBackup;
        try
        {
            new InterruptedCreation(Path.Combine(output, "creation-failure")).CreateTree(failedPath, RegistryTreeOperations.CreateMenuPlan("planned", command, false));
            throw new InvalidOperationException("Expected interrupted creation");
        }
        catch(RegistryOperationException error) { failureBackup = error.BackupPath; }
        check(Exists(failedPath) && !RegistryTreeOperations.CanUndoCreation(failureBackup), "Partial creation remains with a plan but no unsafe automatic undo");
        Reject<IOException>(() => ops.UndoCreation(failureBackup));
        string copied = root + @"\CopiedPlan";
        ops.RestoreData(failureBackup, copied);
        check((string?)Registry.GetValue(copied, "MUIVerb", null) == "planned", "Creation plan data can be copied to a new location after failure");
        string blocker = Path.Combine(output, "creation-backup-blocker");
        File.WriteAllText(blocker, "fixture");
        Reject<IOException>(() => new RegistryTreeOperations(blocker).CreateTree(root + @"\BlockedCreation", RegistryTreeOperations.CreateMenuPlan("blocked", command, false)));
        check(!Exists(root + @"\BlockedCreation"), "Creation backup failure prevents key creation");
        Reject<InvalidOperationException>(() => new RegistryTreeOperations(ops.BackupDirectory, RegistryView.Registry32).UndoCreation(created));

        // Exercise the actual creation form's backend without opening a dialog or touching Shell registrations.
        Assembly assembly = typeof(RegistryTreeOperations).Assembly;
        assembly.GetType("ContextMenuX.Methods.AppString", true)!.GetMethod("LoadStrings")!.Invoke(null, null);
        Type formType = assembly.GetType("ContextMenuX.Controls.NewShellDialog+NewShellForm", true)!;
        using(var form = (Form)Activator.CreateInstance(formType, true)!)
        {
            formType.GetProperty("ShellPath")!.SetValue(form, root + @"\NewShellFixture");
            formType.GetProperty("ItemText")!.SetValue(form, "Form Menu");
            MethodInfo buildCommand = formType.GetMethod("BuildCommand", BindingFlags.Instance | BindingFlags.NonPublic)!;
            MethodInfo addItem = formType.GetMethod("AddNewItem", BindingFlags.Instance | BindingFlags.NonPublic)!;
            formType.GetProperty("ItemFilePath")!.SetValue(form, "note\"pad.exe");
            try { buildCommand.Invoke(form, null); throw new InvalidOperationException("A malformed program path was accepted"); }
            catch(TargetInvocationException error) when(error.InnerException is InvalidDataException) { }
            check(!Exists(root + @"\NewShellFixture"), "Invalid new-shell command is refused before creating a menu");
            formType.GetProperty("ItemFilePath")!.SetValue(form, "notepad.exe");
            formType.GetProperty("Arguments")!.SetValue(form, "/a /b");
            string reviewed = (string)buildCommand.Invoke(form, null)!;
            formType.GetProperty("Arguments")!.SetValue(form, "later edit");
            addItem.Invoke(form, new object[] { "Form Menu", reviewed, false });
            string result = (string)formType.GetProperty("NewItemRegPath")!.GetValue(form)!;
            check((string?)Registry.GetValue(result + @"\command", "", null) == "\"notepad.exe\" /a /b", "Actual new-shell form persists the reviewed command without rebuilding it from the controls");
            Type config = assembly.GetType("ContextMenuX.Methods.AppConfig", true)!;
            string backups = Path.Combine((string)config.GetField("BackupDir")!.GetValue(null)!, "RegistryOperations");
            string snapshot = Directory.GetFiles(backups, "*.registry.json")
                .First(file => { var entry = RegistryTreeOperations.InspectBackup(file); return entry.Source == result && entry.Operation == "CreateTree"; });
            new RegistryTreeOperations(backups).UndoCreation(snapshot);
            check(!Exists(result), "Actual new-shell form result is undoable from its checked creation record");
        }
    }
    sealed class InterruptedCreation : RegistryTreeOperations
    {
        internal InterruptedCreation(string backups) : base(backups) { }
        protected override void WriteTree(RegistryKey target, Tree tree) { target.SetValue("Partial", "keep until reviewed"); throw new IOException("Injected creation interruption"); }
    }
}
