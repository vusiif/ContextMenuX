using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using ContextMenuX.Methods;

internal static class CommandSmoke
{
    internal static void Run(string? renderDirectory)
    {
        int checks = 0;
        void Check(bool condition, string name)
        {
            if(!condition) throw new InvalidOperationException("Command check failed: " + name);
            checks++;
        }
        string executable = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "notepad.exe");
        string arguments = "/a /b \"中文 路径\" \"%1\" ";
        string command = CommandTemplate.Compose(executable, arguments);
        Check(CommandTemplate.TrySplit(command, out string program, out string actualArguments)
            && program == executable && actualArguments == arguments, "argument text and trailing space preserved");
        Check(CommandTemplate.Compose(@"C:\Program Files\工具\tool.exe", "/a /b")
            == "\"C:\\Program Files\\工具\\tool.exe\" /a /b", "multiple arguments are not quoted as one argument");
        Check(CommandTemplate.Compose("\"" + executable + "\"", "") == "\"" + executable + "\"", "already quoted program");
        Check(!CommandTemplate.TrySplit("\"C:\\missing.exe", out _, out _), "unclosed program quote");
        Check(!CommandTemplate.TrySplit("\"\" /a", out _, out _), "empty program");
        Check(!CommandTemplate.TrySplit("\"tool.exe\"/a", out _, out _), "missing argument delimiter");
        Check(CommandTemplate.Inspect(CommandTemplate.Compose(executable, "\"%1\"")).Length == 0, "valid existing executable");
        Check(CommandTemplate.Inspect(CommandTemplate.Compose(executable, "%1")).Any(s => s.Contains("占位符")), "unquoted placeholder");
        Check(CommandTemplate.Inspect(CommandTemplate.Compose(executable, "\"%1\" %V")).Any(s => s.Contains("占位符")), "mixed placeholder quoting");
        Check(CommandTemplate.Inspect(CommandTemplate.Compose(executable, "\"x")).Any(s => s.Contains("未配对")), "unbalanced argument quote");
        Check(CommandTemplate.Inspect(CommandTemplate.Compose(executable, "/a\n/b")).Any(s => s.Contains("换行")), "multiline template");
        Check(CommandTemplate.Inspect(CommandTemplate.Compose(executable, ""), @"C:\ContextMenuX-missing-" + Guid.NewGuid()).Any(s => s.Contains("工作目录")), "missing working directory");
        foreach(string slot in new[] { "%V", "%1" })
            Check(CommandTemplate.Inspect(command, slot).Length == 0, "working directory accepts shell slot " + slot);
        Check(CommandTemplate.Inspect("\"C:\\ContextMenuX-missing-" + Guid.NewGuid() + ".exe\"").Length > 0, "missing executable");
        string? oldVariable = Environment.GetEnvironmentVariable("CONTEXTMENUX_COMMAND_TEST");
        string? oldPath = Environment.GetEnvironmentVariable("PATH");
        try
        {
            Environment.SetEnvironmentVariable("CONTEXTMENUX_COMMAND_TEST", executable);
            Check(CommandTemplate.ResolveProgram("%CONTEXTMENUX_COMMAND_TEST%") == executable, "environment expansion");
            Environment.SetEnvironmentVariable("PATH", Path.GetDirectoryName(executable));
            Check(CommandTemplate.ResolveProgram("notepad") == executable, "PATH executable lookup");
            Check(CommandTemplate.ResolveProgram(@"relative\notepad.exe") == null, "relative executable not silently resolved");
        }
        finally
        {
            Environment.SetEnvironmentVariable("CONTEXTMENUX_COMMAND_TEST", oldVariable);
            Environment.SetEnvironmentVariable("PATH", oldPath);
        }
        Check(CommandTemplate.Preview("tool \"%1\" \"%V\" %LOCALAPPDATA% %* %unknown%", @"C:\对象 a.txt", @"C:\目录 b")
            == "tool \"C:\\对象 a.txt\" \"C:\\目录 b\" %LOCALAPPDATA% %* %unknown%", "sample substitution preserves other tokens");

        Assembly assembly = typeof(CommandTemplate).Assembly;
        string profile = Path.Combine(AppContext.BaseDirectory, "command-profile");
        Directory.CreateDirectory(profile);
        Environment.SetEnvironmentVariable("APPDATA", profile);
        Environment.SetEnvironmentVariable("LOCALAPPDATA", profile);
        assembly.GetType("ContextMenuX.Methods.AppString", true)!.GetMethod("LoadStrings")!.Invoke(null, null);
        Type type = assembly.GetType("ContextMenuX.Controls.CommandEditorDialog", true)!;
        Type shellList = assembly.GetType("ContextMenuX.Controls.ShellList", true)!;
        string missing = Guid.NewGuid().ToString("N");
        const BindingFlags hiddenStatic = BindingFlags.NonPublic | BindingFlags.Static;
        Check(shellList.GetMethod("GetOpenModePath", hiddenStatic)!.Invoke(null, new[] { "." + missing }) == null,
            "missing association does not address the HKCR root");
        Type store = assembly.GetType("ContextMenuX.Controls.ShellStoreDialog+ShellStoreForm", true)!;
        using(var dialog = (Form)Activator.CreateInstance(store, new object?[] { @"HKEY_CURRENT_USER\Software\" + missing, null, false })!)
            Check(!((Button)dialog.AcceptButton!).Enabled, "absent command store cannot be accepted");
        using(var list = (Control)Activator.CreateInstance(shellList)!)
        {
            PropertyInfo scene = shellList.GetProperty("Scene")!;
            scene.SetValue(list, Enum.Parse(scene.PropertyType, "DragDrop"));
            string absent = @"HKEY_CURRENT_USER\Software\" + missing + @"\ShellEx";
            var steps = (System.Collections.IEnumerable)shellList.GetMethod("LoadShellExItems", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(list, new object[] { absent })!;
            foreach(object step in steps) { }
            Check(list.Controls.Count == 1 && !list.Controls[0].Visible, "first drag-drop handler has an empty group available");
        }
        foreach(bool shortcut in new[] { false, true })
        {
            using var form = (Form)Activator.CreateInstance(type, new object?[] { @"HKCU\Software\ContextMenuX.Tests", shortcut })!;
            type.GetProperty("Command")!.SetValue(form, command);
            type.GetProperty("WorkingDirectory")!.SetValue(form, Path.GetDirectoryName(executable));
            form.Show();
            Application.DoEvents();
            Check((string)type.GetProperty("Command")!.GetValue(form)! == command, "opening editor keeps template");
            var preview = (TextBox)type.GetField("preview", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;
            Check(preview.ReadOnly && preview.Height > 20 && preview.Width > 100, "read-only preview layout");
            var validation = (TextBox)type.GetField("validation", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;
            Check(validation.Height > 20 && validation.Text.Contains("校验通过"), "validation layout and content");
            if(renderDirectory != null)
            {
                Directory.CreateDirectory(renderDirectory);
                using var bitmap = new Bitmap(form.Width, form.Height);
                form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
                bitmap.Save(Path.Combine(renderDirectory, shortcut ? "command-shortcut.png" : "command-registry.png"), ImageFormat.Png);
            }
            ((Button)form.CancelButton!).PerformClick();
            Check(form.DialogResult == DialogResult.Cancel, "cancel does not accept changes");
        }
        using(var form = (Form)Activator.CreateInstance(type, new object?[] { null, false })!)
        {
            type.GetProperty("Command")!.SetValue(form, command);
            form.Show();
            Application.DoEvents();
            ((Button)form.AcceptButton!).PerformClick();
            Check(form.DialogResult == DialogResult.OK && (string)type.GetProperty("Command")!.GetValue(form)! == command,
                "accept returns the exact template without executing it");
        }
        Type newShell = assembly.GetType("ContextMenuX.Controls.NewShellDialog+NewShellForm", true)!;
        using(var form = (Form)Activator.CreateInstance(newShell, true)!)
        {
            form.Show();
            Application.DoEvents();
            var button = (Button)newShell.GetField("btnPreview", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;
            Check(button.Visible && button.Bounds.Bottom <= form.ClientSize.Height, "new-shell command editor entry is visible");
            if(renderDirectory != null)
            {
                using var bitmap = new Bitmap(form.Width, form.Height);
                form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
                bitmap.Save(Path.Combine(renderDirectory, "command-new-shell.png"), ImageFormat.Png);
            }
            form.Close();
        }
        Type newOpenWith = assembly.GetType("ContextMenuX.Controls.NewOpenWithDialog+NewOpenWithForm", true)!;
        using(var form = (Form)Activator.CreateInstance(newOpenWith, true)!)
        {
            form.Show();
            Application.DoEvents();
            Label scope = form.Controls.OfType<Label>().Single(label => label.Text.Contains("同名应用项"));
            Check(scope.Visible && scope.Bottom <= form.ClientSize.Height, "OpenWith creation scope and undo guidance are visible");
            if(renderDirectory != null)
            {
                using var bitmap = new Bitmap(form.Width, form.Height);
                form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
                bitmap.Save(Path.Combine(renderDirectory, "command-openwith.png"), ImageFormat.Png);
            }
            form.Close();
        }
        // Exercise the existing creation form without clicking any registry-writing control.
        Type newItem = assembly.GetType("ContextMenuX.Controls.NewItemForm", true)!;
        using(var form = (Form)Activator.CreateInstance(newItem, true)!)
        {
            newItem.GetProperty("ItemFilePath")!.SetValue(form, @"C:\Program Files\tool.exe");
            newItem.GetProperty("Arguments")!.SetValue(form, "/a /b");
            Check((string)newItem.GetProperty("ItemCommand")!.GetValue(form)! == "\"C:\\Program Files\\tool.exe\" /a /b", "actual new-item form uses corrected composition");
        }
        Type shellExecute = assembly.GetType("ContextMenuX.Controls.ShellExecuteDialog", true)!;
        Type newIe = assembly.GetType("ContextMenuX.Controls.NewIEDialog+NewIEForm", true)!;
        using(var form = (Form)Activator.CreateInstance(newIe, true)!)
        {
            newIe.GetProperty("ItemFilePath")!.SetValue(form, @"C:\IE 脚本\menu.html");
            Check((string)newIe.GetProperty("ItemCommand")!.GetValue(form)! == @"C:\IE 脚本\menu.html",
                "IE MenuExt script location is not quoted as an executable");
            newIe.GetProperty("ItemFilePath")!.SetValue(form, "https://example.invalid/menu.html");
            Check((string)newIe.GetProperty("ItemCommand")!.GetValue(form)! == "https://example.invalid/menu.html",
                "IE script URL is preserved without network access");
            form.Show();
            Application.DoEvents();
            Label scope = form.Controls.OfType<Label>().Single(label => label.Text.Contains("MenuExt"));
            Check(scope.Visible && scope.Bottom <= form.ClientSize.Height, "IE creation scope and undo guidance are visible");
            if(renderDirectory != null)
            {
                using var bitmap = new Bitmap(form.Width, form.Height);
                form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
                bitmap.Save(Path.Combine(renderDirectory, "command-ie.png"), ImageFormat.Png);
            }
            form.Close();
        }
        string shellCommand = (string)shellExecute.GetMethod("GetCommand")!.Invoke(null, new object?[]
            { executable, "\"a b\" \"%V\"", "print", 3, @"C:\work folder" })!;
        string unresolvedShellTargetFixture = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "missing.exe");
        string missingTarget = (string)shellExecute.GetMethod("GetCommand")!.Invoke(null, new object?[]
            { unresolvedShellTargetFixture, "\"%V\" %*", "open", 1, null })!;
        string[] launchIssues = (string[])type.GetMethod("InspectCommand", hiddenStatic)!.Invoke(null,
            new object?[] { missingTarget, null, null, null })!;
        Check(launchIssues.Any(issue => issue.StartsWith("ShellExecute 目标") && issue.Contains(unresolvedShellTargetFixture)),
            "final ShellExecute command inspection checks the encoded target");
        bool split = CommandTemplate.TrySplit(shellCommand, out string launcher, out string launcherArguments);
        string payload = launcherArguments.Split(' ')[0];
        Type shellTemplate = Type.GetType("ContextMenuX.Methods.ShellCommand, ContextMenuX.ShellLauncher", true)!;
        Type restart = shellTemplate.Assembly.GetType("ContextMenuX.ShellLauncher.Program", true)!;
        bool Local(string home, string path) => (bool)restart.GetMethod("IsLocalExecutable", hiddenStatic)!.Invoke(null, new[] { home, path })!;
        Check(Local(@"C:\", @"C:\ContextMenuX.exe") && Local(@"C:\App\", @"c:\app\ContextMenuX.exe")
            && !Local(@"C:\App\", @"C:\App\..\Other.exe"), "restart accepts drive roots and rejects path traversal");
        object template = Activator.CreateInstance(shellTemplate,
            new object[] { @"%SystemRoot%\example.exe", "\"%1\" %*", "open", 1, @"%SystemRoot%\%V" })!;
        object Expand(string raw) => shellTemplate.GetMethod("Expand", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(template,
            new object[] { new[] { "payload", @"C:\%SystemRoot%\file.txtx", "childx" }, raw })!;
        string Field(object obj, string field) => (string)shellTemplate.GetProperty(field)!.GetValue(obj)!;
        object empty = Expand("launcher payload |*|");
        Check(Field(empty, "Arguments") == "\"C:\\%SystemRoot%\\file.txt\" ", "empty trimmed argument tail is not a literal placeholder");
        Check(Field(empty, "FileName") == Environment.ExpandEnvironmentVariables(@"%SystemRoot%\example.exe")
            && Field(empty, "Directory") == Environment.ExpandEnvironmentVariables(@"%SystemRoot%\child"),
            "template target and directory expand environment variables without expanding inserted paths");
        Check(Field(Expand("launcher payload |*| \"a b\" c "), "Arguments").EndsWith("\"a b\" c ", StringComparison.Ordinal),
            "shell argument tail preserves quoting and trailing spaces");
        object saved = shellTemplate.GetMethod("Decode", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, new object[] { payload })!;
        object expanded = shellTemplate.GetMethod("Expand", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(saved,
            new object[] { new[] { payload, @"C:\x" }, "" })!;
        Check(split && Path.GetFileName(launcher) == "ContextMenuX.ShellLauncher.exe" && File.Exists(launcher)
            && launcherArguments.EndsWith(" \"%Vx\"") && (string)shellTemplate.GetProperty("FileName")!.GetValue(expanded)! == executable
            && (string)shellTemplate.GetProperty("Arguments")!.GetValue(expanded)! == "\"a b\" \"C:\\\""
            && (string)shellTemplate.GetProperty("Directory")!.GetValue(expanded)! == @"C:\work folder"
            && (string)shellTemplate.GetProperty("Verb")!.GetValue(expanded)! == "print"
            && (int)shellTemplate.GetProperty("WindowStyle")!.GetValue(expanded)! == 3, "ShellExecute keeps typed arguments and Explorer path slots out of executable code");

        using(var form = (Form)Activator.CreateInstance(type, new object?[] { null, false })!)
        {
            const string oldTarget = "notepad.exe";
            const string oldArguments = "\"%V\" \"a,b\" ";
            const string oldDirectory = @"C:\work, folder\";
            static string LegacyLiteral(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
            string legacy = "mshta vbscript:createobject(\"shell.application\").shellexecute("
                + $"{LegacyLiteral(oldTarget)},{LegacyLiteral(oldArguments)},{LegacyLiteral(oldDirectory)},\"print\",3)(close)";
            PropertyInfo commandProperty = type.GetProperty("Command")!;
            bool Browse(string path) => (bool)type.GetMethod("TryReplaceProgram", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(form, new object[] { path })!;
            const string malformed = "\"missing quote.exe /keep";
            commandProperty.SetValue(form, malformed);
            Check(!Browse(executable) && (string)commandProperty.GetValue(form)! == malformed, "browse preserves unparseable commands");
            commandProperty.SetValue(form, command);
            Check(Browse("other.exe") && (string)commandProperty.GetValue(form)! == CommandTemplate.Compose("other.exe", arguments),
                "browse retains valid arguments");
            var migrate = (Button)type.GetField("migrate", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;
            var preview = (TextBox)type.GetField("preview", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;
            commandProperty.SetValue(form, legacy);
            form.Show();
            Application.DoEvents();
            Check(migrate.Visible && (string)commandProperty.GetValue(form)! == legacy, "opening a legacy command offers conversion without changing the text");
            string mixed = legacy.Replace("createobject", "CreateObject").Replace("shellexecute", "ShellExecute").Replace("(close)", "(Close)");
            commandProperty.SetValue(form, mixed);
            Check(migrate.Visible && !Browse(executable) && (string)commandProperty.GetValue(form)! == mixed,
                "mixed-case legacy syntax is recognized and requires explicit conversion");
            type.GetProperty("ReadOnlyTemplate")!.SetValue(form, true);
            Check(!migrate.Visible, "conversion is unavailable in read-only previews");
            type.GetProperty("ReadOnlyTemplate")!.SetValue(form, false);
            migrate.PerformClick();
            string migrated = (string)commandProperty.GetValue(form)!;
            Check(CommandTemplate.TrySplit(migrated, out string migratedLauncher, out string migratedArguments)
                && migratedLauncher == launcher && !migrate.Visible && form.DialogResult == DialogResult.None,
                "conversion stages the current launcher in the editor without accepting the dialog");
            object converted = shellTemplate.GetMethod("Decode", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, new object[] { migratedArguments.Split(' ')[0] })!;
            Check((string)shellTemplate.GetProperty("FileName")!.GetValue(converted)! == oldTarget
                && (string)shellTemplate.GetProperty("Arguments")!.GetValue(converted)! == oldArguments
                && (string)shellTemplate.GetProperty("Directory")!.GetValue(converted)! == oldDirectory
                && (string)shellTemplate.GetProperty("Verb")!.GetValue(converted)! == "print"
                && (int)shellTemplate.GetProperty("WindowStyle")!.GetValue(converted)! == 3,
                "legacy conversion preserves the original shell fields and doubled-quote arguments");
            Check(preview.Text.Contains(oldTarget) && preview.Text.Contains(oldDirectory) && preview.Text.Contains("a,b"),
                "migrated command preview shows the actual target, directory and arguments");

            var validation = (TextBox)type.GetField("validation", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;
            string missingDirectory = Path.Combine(profile, Guid.NewGuid().ToString("N"));
            string missingProgram = Path.Combine(missingDirectory, "missing.exe");
            string missingLegacy = legacy.Replace(oldTarget, missingProgram).Replace(oldDirectory, missingDirectory)
                .Replace(LegacyLiteral(oldArguments), LegacyLiteral("\"unbalanced"));
            commandProperty.SetValue(form, missingLegacy);
            migrate.PerformClick();
            Check(validation.Text.Contains(missingProgram) && validation.Text.Contains("工作目录")
                && validation.Text.Contains("未配对") && !validation.Text.Contains("校验通过"),
                "an installed launcher does not conceal an invalid target, directory or argument list");
            commandProperty.SetValue(form, shellExecute.GetMethod("GetCommand")!.Invoke(null, new object?[]
                { executable, "\"%1\"", "open", 1, Path.GetDirectoryName(executable) }));
            Check(validation.Text.Contains("校验通过"), "a valid launcher and target pass static validation");

            string oldLauncher = CommandTemplate.Compose(@"C:\previous install\ContextMenuX.ShellLauncher.exe", migratedArguments);
            commandProperty.SetValue(form, oldLauncher);
            Check(migrate.Visible && (string)commandProperty.GetValue(form)! == oldLauncher, "relocation must be selected explicitly");
            migrate.PerformClick();
            Check((string)commandProperty.GetValue(form)! == migrated, "relocation preserves the generated launcher's payload");

            foreach(string unsupported in new[] { legacy + " ", legacy.Replace(",3)(close)", ",03)(close)"), oldLauncher + " extra" })
            {
                commandProperty.SetValue(form, unsupported);
                Check(!migrate.Visible && (string)commandProperty.GetValue(form)! == unsupported, "unrecognized script or launcher arguments are not converted");
            }
            commandProperty.SetValue(form, migrated);
            ((Button)form.CancelButton!).PerformClick();
            Check(form.DialogResult == DialogResult.Cancel, "cancel discards staged legacy conversion");
        }
        CheckOpenWith(Check);
        CheckShellLink(Check, profile, executable);
        Console.WriteLine($"Command editor OK: {checks} checks; no command execution or menu writes.");
    }

    static void CheckOpenWith(Action<bool, string> check)
    {
        var method = typeof(ExternalProgram).GetMethod("WithOpenWithFileAsync", BindingFlags.Static | BindingFlags.NonPublic)!;
        Task Invoke(string ext, Func<string, Task> opener) => (Task)method.Invoke(null, new object[] { ext, opener })!;
        foreach(string ext in new[] { "", ".", ".a.", ".bad ", ".txt:stream", @"..\bad", ".a/b" })
        {
            bool rejected = false;
            try { Invoke(ext, _ => throw new InvalidOperationException("invalid extension reached opener")).GetAwaiter().GetResult(); }
            catch(ArgumentException) { rejected = true; }
            check(rejected, "invalid extension refused before starting openas: " + ext);
        }
        string? file = null;
        var completion = new TaskCompletionSource();
        Task pending = Invoke(".测试", path => { file = path; return completion.Task; });
        check(!pending.IsCompleted && File.Exists(file), "openas file remains while the request is pending");
        completion.SetResult();
        Application.DoEvents();
        pending.GetAwaiter().GetResult();
        check(!File.Exists(file), "openas temporary file removed after completion");
        bool failed = false;
        try { Invoke(".test", path => { file = path; throw new IOException("fixture failure"); }).GetAwaiter().GetResult(); }
        catch(IOException) { failed = true; }
        check(failed && !File.Exists(file), "openas temporary file removed on failure");
    }

    static void CheckShellLink(Action<bool, string> check, string profile, string executable)
    {
        string path = Path.Combine(profile, Guid.NewGuid().ToString("N") + ".lnk");
        string arguments = new string('a', 1300);
        string directory = @"C:\" + new string('a', 130) + "\\" + new string('b', 126);
        try
        {
            using(var link = new ShellLink(path) { TargetPath = executable, Arguments = arguments, WorkingDirectory = directory })
                link.Save();
            using var loaded = new ShellLink(path);
            check(loaded.Arguments == arguments, "long shortcut arguments round-trip");
            check(loaded.WorkingDirectory == directory, "260-character shortcut directory round-trips without losing the final character");
            foreach(Action edit in new Action[]
            {
                () => loaded.WorkingDirectory = directory + "x",
                () => loaded.IconLocation = new ShellLink.ICONLOCATION { IconPath = directory + "x" },
                () => loaded.Description = new string('x', 261),
                () => loaded.TargetPath = directory + "x"
            })
            {
                bool refused = false;
                try { edit(); }
                catch(PathTooLongException) { refused = true; }
                check(refused && loaded.WorkingDirectory == directory && loaded.Arguments == arguments,
                    "oversize shortcut field refused before COM mutation");
            }
        }
        finally { File.Delete(path); }
    }
}
