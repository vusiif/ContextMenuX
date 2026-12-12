using ContextMenuX.Methods;
using ContextMenuX.Controls;
using Microsoft.Win32;
using System.Reflection;
using System.Windows.Forms;
using System.Xml;

internal static class LegacyMenuSafetySmoke
{
    internal static void Run(string root, string output, Action<bool, string> check)
    {
        var ops = new RegistryTreeOperations(Path.Combine(output, "legacy-backups"));
        string ie = root + @"\IE";
        string script = @"C:\中文 脚本\menu.html";
        string record = ops.CreateIEMenu(ie, "中文 Menu", script);
        string path = ie + @"\MenuExt\中文 Menu";
        check((string?)Registry.GetValue(path, "", null) == script, "IE creation preserves unquoted script path");
        void Reject<T>(Action action) where T : Exception
        { try { action(); } catch(T) { return; } throw new InvalidOperationException("Expected " + typeof(T).Name); }
        Reject<IOException>(() => ops.CreateIEMenu(ie, "中文 Menu", "other"));
        check((string?)Registry.GetValue(path, "", null) == script, "IE creation refuses an existing menu");
        ops.UndoCreation(record);
        using(var key = RegistryEx.GetRegistryKey(path)) check(key == null, "IE creation can be undone with its completion receipt");
        using(var key = RegistryEx.GetRegistryKey(ie + @"\-MenuExt\Disabled", true, true)) key.SetValue("", "keep");
        Reject<IOException>(() => ops.CreateIEMenu(ie, "Disabled", "other"));
        using(var key = RegistryEx.GetRegistryKey(ie + @"\MenuExt\Disabled")) check(key == null, "Disabled IE menu is not recreated");
        Reject<ArgumentException>(() => ops.CreateIEMenu(ie, "\\", "script"));
        Reject<ArgumentException>(() => ops.CreateIEMenu(ie, "a\\b", "script"));
        Reject<ArgumentException>(() => ops.CreateIEMenu(ie, "", "script"));
        Reject<ArgumentException>(() => ops.CreateIEMenu(ie, "BlankScript", " "));
        using(var key = RegistryEx.GetRegistryKey(ie + @"\MenuExt")) check(key != null && key.ValueCount == 0 && key.SubKeyCount == 0,
            "Invalid IE names and scripts cannot target the MenuExt parent");

        Assembly assembly = typeof(RegistryTreeOperations).Assembly;
        Type config = assembly.GetType("ContextMenuX.Methods.AppConfig", true)!;
        string backups = Path.Combine((string)config.GetField("BackupDir")!.GetValue(null)!, "RegistryOperations");
        Type dialog = assembly.GetType("ContextMenuX.Controls.NewIEDialog", true)!;
        string url = "https://example.invalid/中文%20menu.html?q=1&x=2";
        string result = (string)dialog.GetMethod("CreateRegistration", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, new object[] { ie, "URL", url })!;
        check((string?)Registry.GetValue(result, "", null) == url, "Actual IE form backend preserves URL without accessing it");
        string uiRecord = Directory.GetFiles(backups, "*.registry.json").Single(file => RegistryTreeOperations.InspectBackup(file).Source == result);
        new RegistryTreeOperations(backups).UndoCreation(uiRecord);
        using(var key = RegistryEx.GetRegistryKey(result)) check(key == null, "Actual IE form backend result is undoable");

        void DeleteRow(string typeName, params object[] args)
        {
            var type = assembly.GetType("ContextMenuX.Controls." + typeName, true)!;
            using var row = (Control)Activator.CreateInstance(type,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, args, null)!;
            type.GetMethod("DeleteMe")!.Invoke(row, null);
        }
        string unique = Guid.NewGuid().ToString("N");
        string selectedIE = ie + @"\MenuExt\" + unique;
        string otherIE = ie + @"\-MenuExt\" + unique;
        using(var key = RegistryEx.GetRegistryKey(selectedIE, true, true)) key.SetValue("", script);
        using(var key = RegistryEx.GetRegistryKey(otherIE, true, true)) key.SetValue("", "keep");
        DeleteRow("IEItem", selectedIE);
        check(Registry.GetValue(selectedIE, "", null) == null && (string?)Registry.GetValue(otherIE, "", null) == "keep",
            "IE delete preserves the same-name inactive registration");

        try
        {
            DeleteRow("IEItem", selectedIE);
            throw new InvalidOperationException("Deleting a missing selected menu was reported as successful.");
        }
        catch(TargetInvocationException error) when(error.InnerException is IOException) { }
        check((string?)Registry.GetValue(otherIE, "", null) == "keep",
            "A missing selected IE registration does not redirect deletion to the surviving sibling");

        string app = root + @"\Applications\notepad.exe";
        string command = app + @"\shell\open\command";
        string executable = Path.Combine(Environment.SystemDirectory, "notepad.exe");
        using(var key = RegistryEx.GetRegistryKey(command, true, true)) key.SetValue("", "\"" + executable + "\" \"%1\"");
        using(var key = RegistryEx.GetRegistryKey(app + @"\shell\print\command", true, true)) key.SetValue("", "keep");
        using(var key = RegistryEx.GetRegistryKey(app, true)) key.SetValue("FriendlyAppName", "External");
        DeleteRow("OpenWithItem", command, executable);
        check(Registry.GetValue(command, "", null) == null && (string?)Registry.GetValue(app, "FriendlyAppName", null) == "External"
            && (string?)Registry.GetValue(app + @"\shell\print\command", "", null) == "keep",
            "OpenWith delete preserves other verbs and metadata when the selected verb becomes empty");

        string ext = root + @"\FixtureExtension";
        using(var key = RegistryEx.GetRegistryKey(ext + @"\ShellNew", true, true))
        {
            key.SetValue("NullFile", "");
            key.SetValue("IconPath", "imageres.dll,-2");
        }
        using(var key = RegistryEx.GetRegistryKey(ext + @"\-ShellNew", true, true)) key.SetValue("Data", new byte[] { 42 });
        using(var list = (MyList)Activator.CreateInstance(assembly.GetType("ContextMenuX.Controls.ShellNewList", true)!, true)!)
            DeleteRow("ShellNewItem", list, ext + @"\ShellNew", false, "Fixture");
        using(var key = RegistryEx.GetRegistryKey(ext + @"\ShellNew"))
            check(key == null && Registry.GetValue(ext + @"\-ShellNew", "Data", null) is byte[] { Length: 1 } saved && saved[0] == 42,
                "ShellNew delete preserves a same-name disabled binary template");

        string subPath = root + @"\PrivateSubmenu\Fallback Caption";
        using(var key = RegistryEx.GetRegistryKey(subPath, true, true)) key.SetValue("External", "keep");
        int historyCount = Directory.GetFiles(backups, "*.registry.json").Length;
        Type subItem = assembly.GetType("ContextMenuX.Controls.ShellSubMenuDialog+PrivateMultiItemsList+SubShellItem", true)!;
        using(var control = (Control)Activator.CreateInstance(subItem, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null, new object?[] { null, subPath }, null)!)
        {
            check(((MyListItem)control).Text == "Fallback Caption", "Private submenu keeps a display fallback without writing MUIVerb");
            using var key = RegistryEx.GetRegistryKey(subPath);
            check(key.ValueCount == 1 && (string?)key.GetValue("External") == "keep" && Directory.GetFiles(backups, "*.registry.json").Length == historyCount,
                "Private submenu construction leaves registry data and history unchanged");
        }

        Type enhance = assembly.GetType("ContextMenuX.Controls.EnhanceShellItem", true)!;
        var xml = new XmlDocument();
        xml.LoadXml("<Menu><Value><REG_SZ Text='%WINDIR%'/><REG_EXPAND_SZ Raw='%WINDIR%'/><REG_DWORD Number='0x10'/></Value></Menu>");
        string enhanced = root + @"\Enhanced";
        using(var control = (Control)Activator.CreateInstance(enhance, true)!)
        {
            enhance.GetProperty("RegPath")!.SetValue(control, enhanced);
            enhance.GetProperty("ItemXE")!.SetValue(control, xml.DocumentElement);
            enhance.GetProperty("ItemVisible")!.SetValue(control, true);
        }
        using(var key = RegistryEx.GetRegistryKey(enhanced))
            check((string?)key.GetValue("Text") == Environment.ExpandEnvironmentVariables("%WINDIR%") && (int?)key.GetValue("Number") == 16
                && (string?)key.GetValue("Raw", null, RegistryValueOptions.DoNotExpandEnvironmentNames) == "%WINDIR%"
                && key.GetValueKind("Raw") == RegistryValueKind.ExpandString, "Enhanced XML values retain expansion rules and registry kinds");
        string[] changes = Directory.GetFiles(backups, "*.registry.json").Where(file => RegistryTreeOperations.InspectBackup(file).Source == enhanced).ToArray();
        check(changes.Length == 1 && RegistryTreeOperations.InspectBackup(changes[0]).SnapshotKind == "CreatedTree", "Enhanced XML values share a complete tree creation record");
        new RegistryTreeOperations(backups).UndoCreation(changes[0]);
        using(var key = RegistryEx.GetRegistryKey(enhanced)) check(key == null, "Enhanced XML tree creation is undone as a unit");
    }
}
