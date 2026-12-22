using ContextMenuX.Methods;
using Microsoft.Win32;
using System.Reflection;
using System.Windows.Forms;

internal static class ValueEditorSmoke
{
    internal static void Run(string root, string output, Action<bool, string> check)
    {
        var app = typeof(RegistryEx).Assembly;
        Type Ui(string name) => app.GetType("ContextMenuX.Controls." + name, true)!;
        Control Row(string name, params object?[] args) => (Control)Activator.CreateInstance(Ui(name),
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, args, null)!;
        object? Get(object row, string property) => row.GetType().GetProperty(property)!.GetValue(row);
        void Set(object row, string property, object value) => row.GetType().GetProperty(property)!.SetValue(row, value);
        object Invoke(object owner, string method, params object?[] args) => owner.GetType().GetMethod(method,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!.Invoke(owner, args)!;
        void Refuse(Action action)
        {
            try { action(); }
            catch(TargetInvocationException error) when(error.InnerException is IOException) { return; }
            catch(IOException) { return; }
            throw new InvalidOperationException("A conflicting edit unexpectedly succeeded");
        }

        const string command = @"""%SystemRoot%\System32\notepad.exe""";
        const string icon = @"%SystemRoot%\System32\imageres.dll,-2";
        const RegistryValueKind expand = RegistryValueKind.ExpandString;
        bool Raw(RegistryKey key, string name, string text) => key.GetValueKind(name) == expand
            && (string?)key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) == text;

        string path = root + @"\ValueEdits\TestVerb";
        using var parent = RegistryEx.GetRegistryKey(path, true, true);
        using var target = parent.CreateSubKey("command");
        parent.SetValue("MUIVerb", "%TEMP%", expand);
        parent.SetValue("Icon", icon, expand);
        target.SetValue("", command, expand);
        using var shell = Row("ShellItem", path);
        check((string?)Get(shell, "ItemCommand") == command && (string?)Get(shell, "IconLocation") == icon,
            "Shell controls read raw command and icon paths");
        ToolStripMenuItem Menu(string name) => (ToolStripMenuItem)shell.GetType()
            .GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(shell)!;
        var setTop = Menu("TsiSetTop");
        var setBottom = Menu("TsiSetBottom");
        var onlyWithShift = Menu("TsiOnlyWithShift");
        parent.SetValue("Position", "top", expand);
        Invoke(shell, "RefreshMenuItem");
        check(setTop.Checked && !setBottom.Checked, "Shell position menu reads the current value");
        setBottom.PerformClick();
        check(Raw(parent, "Position", "bottom") && setBottom.Checked && !setTop.Checked,
            "Shell position click preserves the value kind and reads back the result");
        onlyWithShift.PerformClick();
        check(parent.GetValue("Extended") is "" && onlyWithShift.Checked,
            "Shell attribute click adds the marker and reads back the result");
        onlyWithShift.PerformClick();
        check(parent.GetValue("Extended") == null && !onlyWithShift.Checked,
            "Shell attribute click removes the marker and reads back the result");
        parent.SetValue("Extended", "");
        Invoke(shell, "RefreshMenuItem");
        parent.SetValue("Extended", "external", expand);
        Refuse(() => Invoke(shell, "ToggleFlag", onlyWithShift, false));
        check(Raw(parent, "Extended", "external"), "Shell attribute edits preserve concurrent data and type changes");
        parent.DeleteValue("Extended");
        parent.DeleteValue("Position");
        Set(shell, "ItemCommand", command + " /a");
        Set(shell, "ItemText", "%TMP%");
        check(Raw(target, "", command + " /a") && Raw(parent, "MUIVerb", "%TMP%"), "Shell command and label retain expandable type");
        var saveIcon = (Action<string, int>)Invoke(shell, "BeginIconEdit");
        saveIcon(Path.Combine(Environment.SystemDirectory, "imageres.dll"), -3);
        check(Raw(parent, "Icon", icon.Replace("-2", "-3")), "Icon index edits preserve variable path and type");
        Refuse(() => saveIcon("shell32.dll", 1));
        check(Raw(parent, "Icon", icon.Replace("-2", "-3")), "Stale icon editor cannot overwrite a newer selection");

        object edit = Invoke(shell, "BeginCommandEdit");
        target.SetValue("", command + " /a", RegistryValueKind.String);
        Refuse(() => Invoke(shell, "SaveCommand", "ignored", edit));
        check(target.GetValueKind("") == RegistryValueKind.String, "Changing only the value type invalidates command editing");
        edit = Invoke(shell, "BeginCommandEdit");
        target.SetValue("", "external");
        Refuse(() => Invoke(shell, "SaveCommand", "ignored", edit));
        check(target.GetValue("") is "external", "A concurrent command edit is preserved");
        target.SetValue("", new byte[] { 1, 2 });
        Refuse(() => Set(shell, "ItemCommand", "ignored"));
        check(target.GetValue("") is byte[] { Length: 2 }, "Text editors refuse binary commands");

        string iePath = root + @"\ValueEdits\MenuExt\Html";
        using var ieKey = RegistryEx.GetRegistryKey(iePath, true, true);
        ieKey.SetValue("", @"%TMP%\one.html", expand);
        using var ie = Row("IEItem", iePath);
        Set(ie, "ItemCommand", @"%TMP%\two.html");
        check(Raw(ieKey, "", @"%TMP%\two.html"), "IE script retains unexpanded path");

        string openPath = root + @"\ValueEdits\Applications\notepad.exe\shell\open\command";
        using var openKey = RegistryEx.GetRegistryKey(openPath, true, true);
        openKey.SetValue("", command, expand);
        using var open = Row("OpenWithItem", openPath, Path.Combine(Environment.SystemDirectory, "notepad.exe"));
        Set(open, "ItemCommand", command + " /p");
        check(Raw(openKey, "", command + " /p"), "OpenWith edits retain expandable command type");

        string newPath = root + @"\ValueEdits\ShellNew";
        using var newKey = RegistryEx.GetRegistryKey(newPath, true, true);
        newKey.SetValue("Command", command, expand);
        newKey.SetValue("IconPath", icon, expand);
        using var shellNew = Row("ShellNewItem", null, newPath, false, "New");
        Set(shellNew, "ItemCommand", command + " /a");
        check(Raw(newKey, "Command", command + " /a"), "ShellNew retains expandable command type");

        var itemInfo = Activator.CreateInstance(Ui("ItemInfo"))!;
        Set(itemInfo, "Text", "Test");
        object Rule(string name, string valueName, RegistryValueKind kind)
        {
            object rule = Activator.CreateInstance(Ui(name + "+RegRule"))!;
            Set(rule, "RegPath", path);
            Set(rule, "ValueName", valueName);
            Set(rule, "ValueKind", kind);
            return rule;
        }
        object binary = Rule("VisibleRegRuleItem", "Link", RegistryValueKind.Binary);
        Set(binary, "TurnOnValue", new byte[] { 0, 0, 0, 0 });
        parent.SetValue("Link", new byte[] { 1, 0, 0, 0 });
        using var binaryRow = Row("VisibleRegRuleItem", binary, itemInfo);
        check(Get(binaryRow, "ItemVisible") is false, "Binary rules compare bytes, including mismatch without an Off value");
        Set(binaryRow, "ItemVisible", true);
        check(Get(binaryRow, "ItemVisible") is true, "Matching binary rule is enabled");
        parent.SetValue("Link", new byte[] { 9 });
        Refuse(() => Set(binaryRow, "ItemVisible", false));
        check(parent.GetValue("Link") is byte[] { Length: 1 }, "Rule checkbox checks displayed data before writing");
        parent.SetValue("Number", "unreadable");
        object number = Rule("NumberRegRuleItem", "Number", RegistryValueKind.DWord);
        Set(number, "MaxValue", 100);
        using var numberRow = Row("NumberRegRuleItem", number, itemInfo);
        var editor = (NumericUpDown)numberRow.GetType().GetField("NudValue", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(numberRow)!;
        check(!editor.Enabled && parent.GetValue("Number") is "unreadable", "Malformed number remains visible without implicit rewrite");
        object str = Rule("StringRegRuleItem", "Text", RegistryValueKind.String);
        parent.SetValue("Text", "%TEMP%", expand);
        using var strRow = Row("StringRegRuleItem", str, itemInfo);
        check(Get(strRow, "ItemValue") is "%TEMP%", "Detailed text editor reads raw expansion");
        Set(strRow, "ItemValue", "%TMP%");
        check(Raw(parent, "Text", "%TMP%"), "Detailed text editor preserves REG_EXPAND_SZ");

        var ops = new FailingSecondEdit(Path.Combine(output, "edit-failure"));
        parent.SetValue("First", "original");
        parent.SetValue("Second", "keep");
        object Change(string name)
        {
            object start = Invoke(ops, "BeginValueEdit", path, name, true);
            return Invoke(start, "TextChange", path, "replacement", RegistryValueKind.String);
        }
        object first = Change("First");
        var changes = Array.CreateInstance(first.GetType(), 2);
        changes.SetValue(first, 0);
        changes.SetValue(Change("Second"), 1);
        Refuse(() => Invoke(ops, "SaveEdits", changes));
        check(parent.GetValue("First") is "original" && parent.GetValue("Second") is "keep", "A later failure rolls back a completed edit");

        string encoded = (string)Ui("ShellExecuteDialog").GetMethod("GetCommand")!.Invoke(null,
            new object?[] { @"%SystemRoot%\System32\notepad.exe", "/a", "open", 1, null })!;
        CommandTemplate.TrySplit(encoded, out _, out string arguments);
        Type template = Type.GetType("ContextMenuX.Methods.ShellCommand, ContextMenuX.ShellLauncher", true)!;
        object saved = template.GetMethod("Decode", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null,
            new object[] { arguments.Split(' ')[0] })!;
        check(Get(saved, "Directory") is "" && Get(saved, "FileName") is @"%SystemRoot%\System32\notepad.exe",
            "ShellExecute stores environment templates without imposing the program directory");
    }


    internal static void CheckNewMenuName(RegistryKey owned, string name, Action<bool, string> check)
    {
        using var menu = owned.CreateSubKey("ShellNew");
        menu.SetValue("MenuText", "custom");
        menu.SetValue("IconPath", "imageres.dll,-2");
        string path = $@"HKEY_CLASSES_ROOT\{name}\ShellNew";
        Type type = typeof(RegistryEx).Assembly.GetType("ContextMenuX.Controls.ShellNewItem", true)!;
        using var row = (Control)Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null, new object?[] { null, path, false, "fixture" }, null)!;
        var text = type.GetProperty("ItemText")!;
        check((string?)text.GetValue(row) == name && owned.GetValue("FriendlyTypeName") == null,
            "ShellNew falls back to its extension without creating a shared friendly name");
        try { text.SetValue(row, "updated"); throw new InvalidOperationException("Missing association accepted"); }
        catch(TargetInvocationException error) when(error.InnerException is IOException) { }
        check(menu.GetValue("MenuText") is "custom", "Missing file type cannot discard the existing ShellNew label");
        owned.SetValue("", name);
        owned.SetValue("FriendlyTypeName", "%TEMP%", RegistryValueKind.ExpandString);
        var save = (Action<string>)type.GetMethod("BeginTextEdit")!.Invoke(row, new object?[] { null })!;
        menu.SetValue("MenuText", "external");
        try { save("changed"); throw new InvalidOperationException("Stale ShellNew edit accepted"); }
        catch(IOException) { }
        check(menu.GetValue("MenuText") is "external" &&
            owned.GetValue("FriendlyTypeName", null, RegistryValueOptions.DoNotExpandEnvironmentNames) is "%TEMP%",
            "A changed ShellNew label blocks both writes");
        text.SetValue(row, "%TMP%");
        check(menu.GetValue("MenuText") == null && owned.GetValueKind("FriendlyTypeName") == RegistryValueKind.ExpandString &&
            owned.GetValue("FriendlyTypeName", null, RegistryValueOptions.DoNotExpandEnvironmentNames) is "%TMP%",
            "Changing ShellNew name keeps the file type value kind");
    }

    private sealed class FailingSecondEdit(string directory) : RegistryTreeOperations(directory)
    {
        protected override void WriteSingleValue(RegistryKey key, string name, Value value)
        {
            if(name == "Second") throw new IOException("Simulated later write failure.");
            base.WriteSingleValue(key, name, value);
        }
    }
}
