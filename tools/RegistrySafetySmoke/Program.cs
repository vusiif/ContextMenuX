using ContextMenuX.Methods;
using ContextMenuX.Controls;
using Microsoft.Win32;
using System.Reflection;
using System.Text.Json;
using System.Windows.Forms;

internal static class Program
{
    private static readonly string Id = Guid.NewGuid().ToString("N");
    private static readonly string ClassesView32Id = Guid.NewGuid().ToString("N");
    private static readonly string RelativeRoot = @"Software\ContextMenuX.Tests\RegistrySafety-" + Id;
    private static readonly string Root = @"HKEY_CURRENT_USER\" + RelativeRoot;
    private static int passed;

    [STAThread]
    private static int Main(string[] args)
    {
        bool classesView = false;
        string? requestedOutput = null;
        foreach(string argument in args)
        {
            if(argument == "--classes-view") classesView = true;
            else if(requestedOutput == null && !argument.StartsWith("--", StringComparison.Ordinal)) requestedOutput = argument;
            else
            {
                Console.Error.WriteLine("Usage: RegistrySafetySmoke [output-directory] [--classes-view]");
                return 2;
            }
        }
        string output = Path.GetFullPath(requestedOutput ?? Path.Combine(AppContext.BaseDirectory, "results"));
        Directory.CreateDirectory(output);
        Environment.SetEnvironmentVariable("APPDATA", Path.Combine(output, "profile"));
        bool ownsRoot = false;
        try
        {
            Application.SetHighDpiMode(HighDpiMode.SystemAware);
            System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
            using(var existing = Registry.CurrentUser.OpenSubKey(RelativeRoot))
                if(existing != null) throw new InvalidOperationException("Test namespace already exists.");
            using(var key = Registry.CurrentUser.CreateSubKey(RelativeRoot)) ownsRoot = true;
            var operations = new RegistryTreeOperations(Path.Combine(output, "backups"));
            string source = Root + @"\Source";
            Seed(source);
            string original = Data(source);

            string copyBackup = operations.Copy(source, Root + @"\Copy");
            Check(Data(source) == original && Data(Root + @"\Copy") == original, "Copy preserves kinds, raw ExpandString, values and empty children");
            Check(File.Exists(copyBackup + ".sha256") && File.ReadAllText(copyBackup).Contains("SecurityDescriptor"), "Durable backup and ACL metadata exist");
            string expandedDigest = Path.Combine(output, "oversized-digest.registry.json");
            File.Copy(copyBackup, expandedDigest);
            File.WriteAllText(expandedDigest + ".sha256", new string(' ', 257) + File.ReadAllText(copyBackup + ".sha256"));
            Reject<InvalidDataException>(() => RegistryTreeOperations.InspectBackup(expandedDigest));
            string expandedSnapshot = Path.Combine(output, "oversized.registry.json");
            using(var stream = File.Create(expandedSnapshot)) stream.SetLength(64L * 1024 * 1024 + 1);
            Reject<InvalidDataException>(() => RegistryTreeOperations.InspectBackup(expandedSnapshot));
            string statePath = copyBackup + ".state.json";
            byte[] originalState = File.ReadAllBytes(statePath);
            try
            {
                File.WriteAllText(statePath, new string(' ', 128 * 1024 + 1));
                Check(RegistryTreeOperations.InspectBackup(copyBackup).State == "Unknown",
                    "Unreadable or oversized advisory state does not invalidate a verified snapshot");
            }
            finally { File.WriteAllBytes(statePath, originalState); }
            Check(RegistryTreeOperations.InspectBackup(copyBackup).State == "Completed",
                "Historical snapshot and original state remain readable after size rejection");
            string linkPath = Path.Combine(output, "backup-alias");
            bool createdLink = false;
            try
            {
                try { Directory.CreateSymbolicLink(linkPath, operations.BackupDirectory); createdLink = true; }
                catch(Exception error) when(error is IOException or UnauthorizedAccessException)
                { Console.WriteLine("SKIP registry backup link: " + error.Message); }
                if(createdLink)
                {
                    Reject<IOException>(() => RegistryTreeOperations.InspectBackup(Path.Combine(linkPath, Path.GetFileName(copyBackup))));
                    Reject<IOException>(() => new RegistryTreeOperations(linkPath).Copy(source, Root + @"\LinkedBackupTarget"));
                    Check(!Exists(Root + @"\LinkedBackupTarget"), "A linked backup directory is rejected before the registry changes");
                }
            }
            finally { if(createdLink) Directory.Delete(linkPath); }

            Reject<IOException>(() => operations.Copy(source, Root + @"\Copy"));
            Check(Data(Root + @"\Copy") == original, "Existing destination is not overwritten");
            Reject<InvalidOperationException>(() => operations.Copy(source, source + @"\Child"));
            Reject<InvalidOperationException>(() => operations.Copy(source, Root));
            Reject<ArgumentException>(() => operations.Delete("HKCU"));
            Check(Data(source) == original, "Overlap and hive-root operations do not change source");
            Reject<NotSupportedException>(() => operations.Delete(@"HKCC\UnsupportedFixture"));
            Reject<NotSupportedException>(() => operations.Copy(@"HKU\UnsupportedFixture", Root + @"\UnsupportedTarget"));
            Check(!Exists(Root + @"\UnsupportedTarget"), "Unverified hive aliases are rejected before mutation");

            string blocker = Path.Combine(output, "backup-path-is-a-file");
            File.WriteAllText(blocker, "block directory creation");
            Reject<IOException>(() => new RegistryTreeOperations(blocker).Move(source, Root + @"\NoBackupTarget"));
            Check(Data(source) == original && !Exists(Root + @"\NoBackupTarget"), "Backup failure prevents registry mutation");

            using(var empty = RegistryEx.GetRegistryKey(Root + @"\EmptyTarget", true, true)) { }
            operations.TransferIntoEmptyDestination(source, Root + @"\EmptyTarget", false);
            Check(Data(Root + @"\EmptyTarget") == original, "Explicit empty destination remains supported");

            operations.Move(Root + @"\Copy", Root + @"\Moved");
            Check(!Exists(Root + @"\Copy") && Data(Root + @"\Moved") == original, "Move verifies destination before removing source");
            Check(operations.Move(source, source) == null && Data(source) == original, "Same-path move is a no-op");

            string deletedBackup = operations.Delete(Root + @"\Moved");
            Check(!Exists(Root + @"\Moved"), "Delete saves a snapshot then verifies removal");
            operations.RestoreData(deletedBackup, Root + @"\Recovered");
            Check(Data(Root + @"\Recovered") == original, "Data recovery into a new target preserves all value kinds");
            Reject<IOException>(() => operations.RestoreData(deletedBackup, Root + @"\Recovered"));
            Check(operations.Delete(Root + @"\Missing") == null, "Missing delete can be ignored");
            Reject<IOException>(() => operations.Delete(Root + @"\Missing", true));

            var failedCopy = new InterruptedOperations(Path.Combine(output, "copy-failure"), true);
            RegistryOperationException copyError = Reject<RegistryOperationException>(() => failedCopy.Move(source, Root + @"\PartialCopy"));
            Check(Data(source) == original && Exists(Root + @"\PartialCopy") && File.Exists(copyError.BackupPath), "Interrupted copy retains source, partial target and backup");
            operations.RestoreData(copyError.BackupPath, Root + @"\RecoveredCopyFailure");
            Check(Data(Root + @"\RecoveredCopyFailure") == original, "Interrupted copy backup remains recoverable");

            string partialSource = Root + @"\PartialDeleteSource";
            Seed(partialSource);
            var failedDelete = new InterruptedOperations(Path.Combine(output, "delete-failure"), false);
            RegistryOperationException deleteError = Reject<RegistryOperationException>(() => failedDelete.Move(partialSource, Root + @"\CompleteDestination"));
            Check(Data(Root + @"\CompleteDestination") == original && Data(partialSource) != original, "Partial source deletion preserves the verified complete destination");
            operations.RestoreData(deleteError.BackupPath, Root + @"\RecoveredDeleteFailure");
            Check(Data(Root + @"\RecoveredDeleteFailure") == original, "Partial deletion backup recovers all data to a new path");

            string concurrentSource = Root + @"\ConcurrentSource";
            Seed(concurrentSource);
            var concurrent = new ConcurrentOperations(Path.Combine(output, "concurrent"), concurrentSource);
            Reject<RegistryOperationException>(() => concurrent.Move(concurrentSource, Root + @"\ConcurrentTarget"));
            using(var key = RegistryEx.GetRegistryKey(concurrentSource))
                Check((string?)key.GetValue("ExternalChange") == "preserved" && Data(Root + @"\ConcurrentTarget") == original,
                    "Source changes after copying prevent source deletion");

            var denied = new DeniedOperations(Path.Combine(output, "denied"));
            RegistryOperationException deniedError = Reject<RegistryOperationException>(() => denied.Delete(source));
            Check(deniedError.InnerException is UnauthorizedAccessException && Data(source) == original, "Access failures propagate without deleting source");

            string damaged = Path.Combine(output, "damaged.registry.json");
            File.Copy(deletedBackup, damaged, true);
            File.Copy(deletedBackup + ".sha256", damaged + ".sha256", true);
            File.AppendAllText(damaged, "\n");
            Reject<InvalidDataException>(() => operations.RestoreData(damaged, Root + @"\TamperedTarget"));
            Check(!Exists(Root + @"\TamperedTarget"), "Backup integrity failure blocks recovery before writing");

            string export = Path.Combine(output, "verified.reg");
            ExternalProgram.ExportRegistry(source, export);
            Check(File.ReadAllText(export).StartsWith("Windows Registry Editor Version 5.00") && Data(source) == original, "Native .reg export is verified and read-only");
            Reject<IOException>(() => ExternalProgram.ExportRegistry(Root + @"\Missing", Path.Combine(output, "missing.reg")));
            Check(!File.Exists(Path.Combine(output, "missing.reg")), "Missing export fails without creating a backup claim");

            string unusual = Root + @"\UnusualString";
            using(var key = RegistryEx.GetRegistryKey(unusual, true, true)) key.SetValue("Value", "\ud800");
            using(var key = RegistryEx.GetRegistryKey(unusual))
            {
                if((string?)key.GetValue("Value") == "\ud800")
                {
                    Reject<InvalidDataException>(() => operations.Move(unusual, Root + @"\UnusualTarget"));
                    Check((string?)key.GetValue("Value") == "\ud800" && !Exists(Root + @"\UnusualTarget"),
                        "Non-roundtrippable UTF-16 blocks mutation instead of losing data");
                }
                else Console.WriteLine("SKIP: platform normalized the unusual UTF-16 fixture before capture.");
            }

            ValueSafetySmoke.Run(Root, output, Check);
            MergedSourceSmoke.Run(Root, output, Check);
            CreationSafetySmoke.Run(Root, output, Check);
            RegistrationSafetySmoke.Run(Root, output, Check);
            LegacyMenuSafetySmoke.Run(Root, output, Check);
            ShellNewConfigSmoke.Run(Root, Check);
            ShellNewSortingSmoke.Run(Root, output, Check);
            GuidBlockSmoke.Run(Root, output, Check);
            EnhanceTreeSmoke.Run(Root, output, Check);
            ShellExtensionSmoke.Run(Root, output, Check);
            CheckDisplayRefreshDoesNotWrite();
            ShellVisibilitySmoke.Run(Root, output, Check);
            DeleteConfirmationSmoke.Run(Root, output, Check);
            ShellNewDiagnosticsSmoke.Run(Root, output, Check);
            SubmenuOrderSmoke.Run(Root, output, Check);
            if(classesView)
            {
                ClassesViewSmoke.Run(Id, output, RegistryView.Registry64, Check);
                ClassesViewSmoke.Run(ClassesView32Id, output, RegistryView.Registry32, Check);
            }

            SaveResult(output, classesView, true, null, operations.BackupDirectory);
            Console.WriteLine($"Registry safety checks passed: {passed}. Registry writes were limited to dedicated HKCU fixtures.");
            return 0;
        }
        catch(Exception exception)
        {
            Console.Error.WriteLine(exception);
            SaveResult(output, classesView, false, exception.ToString(), null);
            return 1;
        }
        finally
        {
            // This exact GUID child is created by this invocation, never a real menu path.
            if(ownsRoot && Guid.TryParseExact(Id, "N", out _) && RelativeRoot == @"Software\ContextMenuX.Tests\RegistrySafety-" + Id)
                Registry.CurrentUser.DeleteSubKeyTree(RelativeRoot, false);
        }
    }

    private static void SaveResult(string output, bool classesView, bool success, string? error, string? backupDirectory)
    {
        var result = new
        {
            Success = success,
            Passed = passed,
            TestRoot = Root,
            ClassesViewTestRoot = classesView ? ClassesViewSmoke.UserRoot(Id) : null,
            ClassesView32TestRoot = classesView ? ClassesViewSmoke.UserRoot(ClassesView32Id) : null,
            BackupDirectory = backupDirectory,
            Error = error
        };
        File.WriteAllText(Path.Combine(output, "result.json"), JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static void Seed(string path)
    {
        using var key = RegistryEx.GetRegistryKey(path, true, true);
        key.SetValue("", "中文 default", RegistryValueKind.String);
        key.SetValue("Expand", @"%USERPROFILE%\literal", RegistryValueKind.ExpandString);
        key.SetValue("Dword", int.MinValue, RegistryValueKind.DWord);
        key.SetValue("Qword", long.MinValue + 1, RegistryValueKind.QWord);
        key.SetValue("Binary", new byte[] { 0, 17, 255 }, RegistryValueKind.Binary);
        key.SetValue("None", new byte[] { 3, 0, 7 }, RegistryValueKind.None);
        key.SetValue("Multi", new[] { "first", "中文" }, RegistryValueKind.MultiString);
        using(var child = key.CreateSubKey("Nested")) child.SetValue("Value", "nested");
        using(var empty = key.CreateSubKey("Empty")) { }
    }

    private static void CheckDisplayRefreshDoesNotWrite()
    {
        typeof(RegistryEx).Assembly.GetType("ContextMenuX.Methods.AppString", true)!.GetMethod("LoadStrings")!.Invoke(null, null);
        string path = Root + @"\UiVerb";
        using(var key = RegistryEx.GetRegistryKey(path, true, true))
        {
            key.SetValue("MUIVerb", "Fixture");
            using(var command = key.CreateSubKey("command")) command.SetValue("", "notepad.exe");
        }
        Type type = typeof(RegistryEx).Assembly.GetType("ContextMenuX.Controls.ShellItem", true)!;
        using var item = (Control)Activator.CreateInstance(type, new object[] { path })!;
        using var first = new Panel();
        using var second = new Panel();
        first.Controls.Add(item);
        using(var key = RegistryEx.GetRegistryKey(path, true)) key.SetValue("LegacyDisable", "");
        string before = Data(path);
        second.Controls.Add(item);
        Check(Data(path) == before, "Reparenting after an external state change does not invoke menu writes");
        var checkbox = (MyCheckBox)type.GetProperty("ChkVisible")!.GetValue(item)!;
        Check(!checkbox.Checked, "Display refresh reflects the actual disabled state without writing");
        Type config = typeof(RegistryEx).Assembly.GetType("ContextMenuX.Methods.AppConfig", true)!;
        string backups = Path.Combine((string)config.GetField("BackupDir")!.GetValue(null)!, "RegistryOperations");
        int snapshotsBefore = Directory.Exists(backups) ? Directory.GetFiles(backups, "*.registry.json").Length : 0;
        string commandText = CommandTemplate.Compose(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "notepad.exe"), "/a /b");
        type.GetProperty("ItemText")!.SetValue(item, "Edited 中文");
        type.GetProperty("ItemCommand")!.SetValue(item, commandText);
        type.GetProperty("IconLocation")!.SetValue(item, @"%SystemRoot%\system32\notepad.exe,0");
        using(var key = RegistryEx.GetRegistryKey(path))
        using(var command = key.OpenSubKey("command"))
            Check((string?)key.GetValue("MUIVerb") == "Edited 中文" && (string?)command?.GetValue("") == commandText
                && (string?)key.GetValue("Icon") == @"%SystemRoot%\system32\notepad.exe,0", "Actual ShellItem text, command and icon editing preserve entered data");
        Check(Directory.GetFiles(backups, "*.registry.json").Length >= snapshotsBefore + 3, "Actual ShellItem editing creates single-value snapshots");
        type.GetProperty("ItemVisible")!.SetValue(item, true);
        Check((bool)type.GetProperty("ItemVisible")!.GetValue(item)!, "Actual ShellItem enable operation succeeds on dedicated fixture");
        type.GetProperty("ItemVisible")!.SetValue(item, false);
        Check(!(bool)type.GetProperty("ItemVisible")!.GetValue(item)!, "Actual ShellItem disable operation succeeds on dedicated fixture");
    }

    private static bool Exists(string path) { using var key = RegistryEx.GetRegistryKey(path); return key != null; }
    private static string Data(string path)
    {
        using var key = RegistryEx.GetRegistryKey(path);
        if(key == null) throw new InvalidOperationException("Expected test key is missing.");
        var values = key.GetValueNames().OrderBy(n => n, StringComparer.Ordinal)
            .Select(n => new { Name = n, Kind = key.GetValueKind(n), Data = key.GetValue(n, null, RegistryValueOptions.DoNotExpandEnvironmentNames) }).ToArray();
        var children = key.GetSubKeyNames().OrderBy(n => n, StringComparer.Ordinal).Select(n => new { Name = n, Data = Data(path + "\\" + n) }).ToArray();
        return JsonSerializer.Serialize(new { Values = values, Children = children });
    }
    private static void Check(bool condition, string message)
    {
        if(!condition) throw new InvalidOperationException(message);
        passed++;
        Console.WriteLine("PASS: " + message);
    }
    private static T Reject<T>(Action action) where T : Exception
    {
        try { action(); }
        catch(T exception) { return exception; }
        throw new InvalidOperationException("Expected " + typeof(T).Name);
    }
    private sealed class InterruptedOperations : RegistryTreeOperations
    {
        private readonly bool copy;
        public InterruptedOperations(string directory, bool copy) : base(directory) => this.copy = copy;
        protected override void WriteTree(RegistryKey target, Tree tree)
        {
            if(!copy) { base.WriteTree(target, tree); return; }
            target.SetValue("Partial", "injected partial copy");
            throw new IOException("Injected copy interruption.");
        }
        protected override void DeleteCore(string path)
        {
            using(var key = RegistryEx.GetRegistryKey(path, true)) key.DeleteSubKeyTree("Nested", true);
            throw new IOException("Injected partial deletion.");
        }
    }
    private sealed class DeniedOperations : RegistryTreeOperations
    {
        public DeniedOperations(string directory) : base(directory) { }
        protected override void DeleteCore(string path) => throw new UnauthorizedAccessException("Injected access denial.");
    }
    private sealed class ConcurrentOperations : RegistryTreeOperations
    {
        private readonly string source;
        public ConcurrentOperations(string directory, string source) : base(directory) => this.source = source;
        protected override void WriteTree(RegistryKey target, Tree tree)
        {
            base.WriteTree(target, tree);
            using(var key = RegistryEx.GetRegistryKey(source, true)) key.SetValue("ExternalChange", "preserved");
        }
    }
}
