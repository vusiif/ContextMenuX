using ContextMenuX.Methods;
using Microsoft.Win32;
using System.Reflection;
using System.Windows.Forms;

internal static class ShellExtensionSmoke
{
    internal static void Run(string root, string output, Action<bool, string> check)
    {
        string backups = Path.Combine(output, "handler-backups");
        var ops = new RegistryTreeOperations(backups);
        Guid guid = Guid.NewGuid(), other = Guid.NewGuid();
        bool Exists(string path) { using var key = RegistryEx.GetRegistryKey(path); return key != null; }
        void Reject<T>(Action action) where T : Exception { try { action(); } catch(T) { return; } throw new InvalidOperationException("Expected " + typeof(T).Name); }
        void Seed(string path, Guid value, string extra)
        {
            using var key = RegistryEx.GetRegistryKey(path, true, true);
            key.SetValue("", value.ToString("B")); key.SetValue("External", extra);
            using var child = key.CreateSubKey("Child"); child.SetValue("Bytes", new byte[] { 0, 255 }, RegistryValueKind.Binary);
        }
        string scene = root + @"\HandlerScene";
        string inactive = scene + @"\-ContextMenuHandlers\Handler", active = scene + @"\ContextMenuHandlers\Handler";
        Seed(inactive, guid, "keep");
        check(!ops.IsShellExtensionVisible(scene, guid), "disabled-only ShellEx registration is not reported as enabled");
        string[] enabled = ops.SetShellExtensionVisible(scene, "IgnoredName", guid, true);
        check(Exists(active) && !Exists(inactive) && (string?)Registry.GetValue(active, "External", null) == "keep"
            && ((byte[])Registry.GetValue(active + @"\Child", "Bytes", null)!).SequenceEqual(new byte[] { 0, 255 }), "enabling moves the existing disabled handler with all values and children");
        check(enabled.Length == 1 && RegistryTreeOperations.InspectBackup(enabled[0]).Operation == "Move", "re-enabling an existing handler records a guarded move");
        check(ops.SetShellExtensionVisible(scene, "Handler", guid, true).Length == 0, "already-enabled handler is a no-op");
        ops.SetShellExtensionVisible(scene, "Handler", guid, false);
        check(!Exists(active) && Exists(inactive) && (string?)Registry.GetValue(inactive, "External", null) == "keep", "disabling moves handler data instead of deleting it");
        check(ops.SetShellExtensionVisible(scene, "Handler", guid, false).Length == 0, "already-disabled handler is a no-op");

        string fresh = root + @"\FreshHandler";
        Seed(fresh + @"\ContextMenuHandlers\SameName", other, "unrelated");
        string created = ops.SetShellExtensionVisible(fresh, "SameName", guid, true).Single();
        string newPath = RegistryTreeOperations.InspectBackup(created).Source;
        check(newPath.EndsWith(@"\SameName (1)") && RegistryTreeOperations.CanUndoCreation(created)
            && (string?)Registry.GetValue(fresh + @"\ContextMenuHandlers\SameName", "External", null) == "unrelated", "new handler uses a complete creation receipt and avoids unrelated name collisions");
        ops.UndoCreation(created);
        check(!ops.IsShellExtensionVisible(fresh, guid) && ops.IsShellExtensionVisible(fresh, other), "new handler undo removes only its own verified tree");

        string fallback = root + @"\GuidNameHandler";
        using(var key = RegistryEx.GetRegistryKey(fallback + @"\ContextMenuHandlers\" + guid.ToString("B"), true, true)) key.SetValue("External", "name-based");
        ops.SetShellExtensionVisible(fallback, "Name", guid, false);
        check(!ops.IsShellExtensionVisible(fallback, guid) && (string?)Registry.GetValue(fallback + @"\-ContextMenuHandlers\" + guid.ToString("B"), "External", null) == "name-based", "GUID-named registration with no default value remains supported");

        string multi = root + @"\MultipleHandlers";
        Seed(multi + @"\ContextMenuHandlers\One", guid, "one"); Seed(multi + @"\ContextMenuHandlers\Two", guid, "two");
        Seed(multi + @"\-ContextMenuHandlers\One", other, "collision");
        check(ops.SetShellExtensionVisible(multi, "Unused", guid, false).Length == 2 && !ops.IsShellExtensionVisible(multi, guid)
            && (string?)Registry.GetValue(multi + @"\-ContextMenuHandlers\One", "External", null) == "collision", "disabling all matching active handlers preserves unrelated disabled collisions");
        Reject<IOException>(() => ops.SetShellExtensionVisible(multi, "Unused", guid, true));
        check(!ops.IsShellExtensionVisible(multi, guid) && Exists(multi + @"\-ContextMenuHandlers\Two"), "multiple disabled matches are refused without choosing or overwriting one");

        Reject<ArgumentException>(() => ops.SetShellExtensionVisible(root + @"\InvalidHandler", "a\\b", guid, true));
        Reject<ArgumentException>(() => ops.SetShellExtensionVisible(root + @"\InvalidHandler", "Name", Guid.Empty, true));
        check(!Exists(root + @"\InvalidHandler"), "invalid handler name or GUID cannot create parent keys");
        string blocker = Path.Combine(output, "handler-backup-blocker"); File.WriteAllText(blocker, "fixture");
        var blocked = new RegistryTreeOperations(blocker);
        Reject<IOException>(() => blocked.SetShellExtensionVisible(root + @"\BlockedHandler", "Name", guid, true));
        Reject<IOException>(() => blocked.SetShellExtensionVisible(scene, "Handler", guid, true));
        check(!Exists(root + @"\BlockedHandler") && Exists(inactive) && !Exists(active), "backup failure prevents both handler creation and re-enabling moves");
        string absentBackups = Path.Combine(output, "handler-read-only-backups");
        check(!new RegistryTreeOperations(absentBackups).IsShellExtensionVisible(root + @"\AbsentHandler", guid) && !Directory.Exists(absentBackups), "handler state reads do not create registry or history directories");

        MethodInfo transfer = typeof(RegistryTreeOperations).GetMethod("Transfer", BindingFlags.Instance | BindingFlags.NonPublic)!;
        string refusedTarget = scene + @"\ContextMenuHandlers\IdentityChanged";
        try { transfer.Invoke(ops, new object[] { inactive, refusedTarget, true, false, (Func<RegistryTreeOperations.Tree, bool>)(_ => false), false }); throw new InvalidOperationException("Expected source identity refusal"); }
        catch(TargetInvocationException error) when(error.InnerException is IOException) { }
        check(Exists(inactive) && !Exists(refusedTarget), "source identity guard refuses a changed handler before destination creation");

        string partial = root + @"\PartialHandlers";
        Seed(partial + @"\ContextMenuHandlers\One", guid, "one"); Seed(partial + @"\ContextMenuHandlers\Two", guid, "two");
        string partialBackups = Path.Combine(output, "handler-partial-backups");
        Reject<IOException>(() => new InterruptedSecondMove(partialBackups).SetShellExtensionVisible(partial, "Name", guid, false));
        var states = Directory.GetFiles(partialBackups, "*.registry.json").Select(RegistryTreeOperations.InspectBackup).ToArray();
        check(states.Count(info => info.State == "Completed") == 1 && states.Count(info => info.State == "Failed") == 1
            && ops.IsShellExtensionVisible(partial, guid), "multi-handler failure retains per-move records and actual partially enabled state");

        Type handlerType = typeof(RegistryTreeOperations).Assembly.GetType("ContextMenuX.Controls.ShellExItem", true)!;
        foreach(string kind in new[] { "ContextMenuHandlers", "DragDropHandlers" })
        {
            string selected = root + @"\Selected\" + kind + @"\Entry";
            string sibling = root + @"\Selected\-" + kind + @"\Entry";
            Seed(selected, guid, "selected");
            using var row = (Control)Activator.CreateInstance(handlerType, guid, selected)!;
            var visible = handlerType.GetProperty("ItemVisible")!;
            var delete = handlerType.GetMethod("DeleteMe")!;
            Seed(selected, other, "changed");
            void Refuse(Action action)
            {
                try { action(); }
                catch(TargetInvocationException error) when(error.InnerException is IOException) { return; }
                throw new InvalidOperationException("Stale handler row changed a replacement registration.");
            }
            Refuse(() => visible.SetValue(row, false));
            Refuse(() => delete.Invoke(row, null));
            check((string?)Registry.GetValue(selected, "", null) == other.ToString("B") && !Exists(sibling),
                kind + " rejects stale toggle and deletion after GUID replacement");
            Seed(selected, guid, "selected");
            Seed(sibling, other, "preserved");
            delete.Invoke(row, null);
            check(!Exists(selected) && (string?)Registry.GetValue(sibling, "", null) == other.ToString("B")
                && (string?)Registry.GetValue(sibling, "External", null) == "preserved",
                kind + " deletes only the selected row, preserving a same-name disabled handler");
        }

        Type itemType = typeof(RegistryTreeOperations).Assembly.GetType("ContextMenuX.Controls.EnhanceShellExItem", true)!;
        using(var control = (Control)Activator.CreateInstance(itemType, true)!)
        {
            string actual = root + @"\ActualEnhanceHandler";
            itemType.GetProperty("ShellExPath")!.SetValue(control, actual); itemType.GetProperty("DefaultKeyName")!.SetValue(control, "Actual"); itemType.GetProperty("Guid")!.SetValue(control, guid);
            itemType.GetProperty("ItemVisible")!.SetValue(control, true);
            check((bool)itemType.GetProperty("ItemVisible")!.GetValue(control)! && Exists(actual + @"\ContextMenuHandlers\Actual"), "actual enhanced ShellEx control enables a handler through guarded creation");
            itemType.GetProperty("ItemVisible")!.SetValue(control, false);
            check(!(bool)itemType.GetProperty("ItemVisible")!.GetValue(control)! && Exists(actual + @"\-ContextMenuHandlers\Actual"), "actual enhanced ShellEx control reports disabled state and preserves its registration");
        }
    }

    sealed class InterruptedSecondMove : RegistryTreeOperations
    {
        int moves, depth;
        internal InterruptedSecondMove(string backups) : base(backups) { }
        protected override void WriteTree(RegistryKey target, Tree tree)
        {
            if(depth == 0 && ++moves == 2) { target.SetValue("Partial", "retained"); throw new IOException("Injected second handler move interruption"); }
            depth++;
            try { base.WriteTree(target, tree); }
            finally { depth--; }
        }
    }
}
