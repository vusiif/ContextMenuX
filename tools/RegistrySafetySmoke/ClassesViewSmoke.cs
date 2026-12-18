using ContextMenuX.Methods;
using Microsoft.Win32;
using System.Windows.Forms;

internal static class ClassesViewSmoke
{
    private static string ClassName(string id) => "ContextMenuX.Tests.Class-" + Guid.ParseExact(id, "N").ToString("N");
    internal static string UserRoot(string id) => @"HKEY_CURRENT_USER\Software\Classes\" + ClassName(id);

    internal static void Run(string id, string output, RegistryView view, Action<bool, string> report)
    {
        void Check(bool result, string message) => report(result, $"{view}: {message}");
        using var user = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, view);
        using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
        using var merged = RegistryKey.OpenBaseKey(RegistryHive.ClassesRoot, view);
        string name = ClassName(id), relative = @"Software\Classes\" + name;
        bool Exists(RegistryKey hive, string path) { using var key = hive.OpenSubKey(path); return key != null; }
        if(Exists(user, relative) || Exists(machine, relative) || Exists(merged, name))
            throw new IOException("Test class already exists.");

        var ops = new RegistryTreeOperations(Path.Combine(output, view + "-classes-backups"), view);
        var other = new RegistryTreeOperations(Path.Combine(output, view + "-wrong-view"),
            view == RegistryView.Registry32 ? RegistryView.Registry64 : RegistryView.Registry32);
        void RefuseWrongView(Action restore)
        {
            try { restore(); }
            catch(InvalidOperationException) { return; }
            throw new InvalidOperationException("A backup was accepted in the wrong registry view.");
        }
        string logical = @"HKEY_CLASSES_ROOT\" + name;
        string verb = @"\shell\FixtureVerb", disabled = @"\shell\-FixtureVerb";
        string physical = UserRoot(id) + verb;
        const string command = "\"C:\\ContextMenuX-Test\\Fixture.exe\" \"%1\"";
        using(var owned = user.CreateSubKey(relative)) { }
        try
        {
            string created = ops.CreateTree(logical + verb, RegistryTreeOperations.CreateMenuPlan("Fixture menu", command, false));
            RefuseWrongView(() => other.UndoCreation(created));
            Check(Exists(user, relative + verb) && !Directory.Exists(other.BackupDirectory),
                "Wrong-view creation undo is rejected before touching the registration");
            var info = RegistryTreeOperations.InspectBackup(created);
            Check(ops.Move(logical + verb, physical) == null && ops.Move(physical, logical + verb) == null,
                "Moving between logical and physical aliases is a no-op in either direction");
            using(var key = merged.OpenSubKey(name + verb + @"\command"))
                Check(info.Source == physical && info.View == view && (string?)key?.GetValue("") == command && !Exists(machine, relative),
                    "HKCR creation resolves to user Classes and is visible through the requested merged view");

            string edited = ops.SetValue(logical + verb, "MUIVerb", "Edited menu");
            RefuseWrongView(() => other.RestoreValue(edited));
            RefuseWrongView(() => other.RestoreValueToNewKey(edited, physical + "Copy"));
            Check(!Exists(user, relative + verb + "Copy") && !Directory.Exists(other.BackupDirectory),
                "Wrong-view original and new-target value restores are refused before writes");
            using(var key = user.OpenSubKey(relative + verb))
                Check(RegistryTreeOperations.InspectBackup(edited).Source == physical && (string?)key?.GetValue("MUIVerb") == "Edited menu",
                    "HKCR value edit records the physical user Classes location");
            try { ops.UndoCreation(created); throw new InvalidOperationException("Expected creation conflict."); }
            catch(IOException) { }
            Check(Exists(merged, name + verb), "HKCR creation undo preserves a menu edited after creation");
            ops.RestoreValue(edited);
            if(view == RegistryView.Registry32)
            {
                using var key = user.OpenSubKey(relative + verb);
                Check((string?)key?.GetValue("MUIVerb") == "Fixture menu", "restore applies to the Registry32 handle");
            }

            if(view == RegistryView.Registry64)
            {
                using(var owner = user.OpenSubKey(relative, true)!) ValueEditorSmoke.CheckNewMenuName(owner, name, Check);
                var itemType = typeof(RegistryTreeOperations).Assembly.GetType("ContextMenuX.Controls.ShellItem", true)!;
                using var item = (Control)Activator.CreateInstance(itemType, logical + verb)!;
                var visible = itemType.GetProperty("ItemVisible")!;
                visible.SetValue(item, false);
                Check(visible.GetValue(item) is false && Registry.GetValue(physical, "LegacyDisable", null) != null,
                    "actual ShellItem disable writes the visibility flag through HKCR to user Classes");
                visible.SetValue(item, true);
                Check(visible.GetValue(item) is true && Registry.GetValue(physical, "LegacyDisable", null) == null,
                    "actual ShellItem re-enable clears the visibility flag through HKCR");
            }

            string moved = ops.Move(logical + verb, logical + disabled);
            Check(!Exists(merged, name + verb) && Exists(merged, name + disabled) && RegistryTreeOperations.InspectBackup(moved).Source == physical,
                "HKCR tree move records its physical source");
            ops.Move(logical + disabled, logical + verb);
            using(var key = merged.OpenSubKey(name + verb + @"\command"))
                Check(!Exists(merged, name + disabled) && (string?)key?.GetValue("") == command, "HKCR move back preserves the original command");

            string deleted = ops.Delete(logical + verb, true);
            Check(!Exists(merged, name + verb) && RegistryTreeOperations.InspectBackup(deleted).Source == physical,
                "HKCR deletion removes the fixture verb and preserves a physical restore record");
            RefuseWrongView(() => other.RestoreData(deleted, physical));
            Check(!Exists(user, relative + verb) && !Directory.Exists(other.BackupDirectory),
                "Wrong-view tree restore is refused even for a shared Classes path");
            ops.RestoreData(deleted, physical);
            using(var key = merged.OpenSubKey(name + verb + @"\command"))
                Check((string?)key?.GetValue("") == command && !Exists(machine, relative), "restore to user Classes is visible through HKCR without a machine registration");

            string another = ops.CreateTree(logical + @"\shell\UndoVerb", RegistryTreeOperations.CreateMenuPlan("Undo", command, false));
            ops.UndoCreation(another);
            Check(!Exists(merged, name + @"\shell\UndoVerb") && Exists(merged, name + verb), "HKCR creation undo removes only its verified verb");
        }
        finally { user.DeleteSubKeyTree(relative, false); }
        Check(!Exists(user, relative) && !Exists(merged, name) && !Exists(machine, relative), "temporary class is absent in user, machine and merged views after cleanup");
    }
}
