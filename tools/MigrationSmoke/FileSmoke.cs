using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;
using ContextMenuX.Methods;

internal static class FileSmoke
{
    internal static void Run(string? renderDirectory)
    {
        string output = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "file-safety-results"));
        Directory.CreateDirectory(output);
        string fixture = Path.Combine(output, "fixture-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(fixture);
        string profile = Path.Combine(output, "profile");
        Directory.CreateDirectory(profile);
        Environment.SetEnvironmentVariable("APPDATA", profile);
        Environment.SetEnvironmentVariable("LOCALAPPDATA", profile);
        var ops = new FileOperations(Path.Combine(output, "backups"));
        int checks = 0;
        File.WriteAllText(Path.Combine(output, "result.json"), JsonSerializer.Serialize(new { Success = false, Status = "Running", Fixture = fixture }));
        void Check(bool success, string message) { if(!success) throw new InvalidOperationException(message); checks++; Console.WriteLine("PASS file: " + message); }
        T Reject<T>(Action action) where T : Exception
        {
            try { action(); } catch(T error) { return error; }
            throw new InvalidOperationException("Expected " + typeof(T).Name);
        }
        try
        {
            bool started = false;
            void MarkStarted() => started = true;
            Reject<ArgumentException>(() => ops.Execute("NonLocalPath", new[] { "//example.invalid/share/item" }, MarkStarted));
            Reject<ArgumentException>(() => ops.Execute("DevicePath", new[] { "//?/C:/fixture/item" }, MarkStarted));
            string backupDir = Path.Combine(fixture, "Snapshots");
            var trailingBackup = new FileOperations(backupDir + Path.DirectorySeparatorChar);
            Reject<InvalidOperationException>(() => trailingBackup.Execute("ReservedPath",
                new[] { Path.Combine(backupDir, "item") }, MarkStarted));
            Check(!started && !Directory.Exists(backupDir), "Non-local paths and backup descendants are rejected before capture or action");
            trailingBackup.Execute("SiblingPath", new[] { Path.Combine(fixture, "SnapshotsSibling", "item") }, MarkStarted);
            Check(started, "Backup protection allows a sibling with the same prefix");

            string file = Path.Combine(fixture, "中文 file.bin"), ini = Path.Combine(fixture, "desktop.ini");
            var generalize = typeof(FileOperations).Assembly.GetType("ContextMenuX.Methods.WinXHasher", true)!
                .GetMethod("GetGeneralizePath", BindingFlags.Static | BindingFlags.NonPublic)!;
            string mixedCasePath = Path.Combine(Environment.SystemDirectory.ToLowerInvariant(), "Tool.exe");
            Check((string?)generalize.Invoke(null, new object[] { mixedCasePath }) == @"{1ac14e77-02e7-4e5d-b744-2eb1ae5198b7}\Tool.exe",
                "WinX generalizes the System32 prefix regardless of its case");
            // Hold the prepared receipt without delete sharing while the action finishes.
            var lockedOps = new FileOperations(Path.Combine(fixture, "receipts"));
            string receiptTarget = Path.Combine(fixture, "receipt-test.txt");
            int actions = 0;
            System.Threading.Thread? release = null;
            string receipt = lockedOps.Execute("Test.BriefLock", new[] { receiptTarget }, () =>
            {
                actions++;
                File.WriteAllText(receiptTarget, "once");
                string state = Directory.GetFiles(lockedOps.BackupDirectory, "*.result.json").Single();
                var handle = File.Open(state, FileMode.Open, FileAccess.Read, FileShare.Read);
                release = new System.Threading.Thread(() => { System.Threading.Thread.Sleep(45); handle.Dispose(); });
                release.Start();
            });
            release!.Join();
            Check(actions == 1 && FileOperations.Status(receipt) == "Completed", "short receipt lock clears without replaying the action");
            FileStream? held = null;
            try
            {
                Reject<FileOperationException>(() => lockedOps.Execute("Test.PersistentLock", new[] { receiptTarget }, () =>
                {
                    actions++;
                    File.WriteAllText(receiptTarget, "twice");
                    string state = Directory.GetFiles(lockedOps.BackupDirectory, "*.result.json").Single(path => path != receipt + ".result.json");
                    held = File.Open(state, FileMode.Open, FileAccess.Read, FileShare.Read);
                }));
            }
            finally { held?.Dispose(); }
            string pending = Directory.GetFiles(lockedOps.BackupDirectory, "*.files.json").Single(path => path != receipt);
            Check(held != null && actions == 2 && FileOperations.Status(pending) == "Prepared"
                && FileOperations.Status(receipt) == "Completed" && Directory.GetFiles(lockedOps.BackupDirectory, "*.tmp").Length == 0,
                "persistent receipt lock fails closed and leaves both receipts intact");
            bool aliasAction = false;
            Reject<ArgumentException>(() => ops.Execute("Test.PathAlias", new[] { Path.Combine(fixture, "alias.bin.") }, () => aliasAction = true));
            Reject<ArgumentException>(() => ops.Execute("Test.PathAlias", new[] { fixture + "/alias.bin " }, () => aliasAction = true));
            Check(!aliasAction && !File.Exists(Path.Combine(fixture, "alias.bin")), "raw trailing-dot and space path aliases are refused before normalization or action");
            byte[] original = { 0, 1, 2, 255 };
            File.WriteAllBytes(file, original);
            File.WriteAllText(ini, "[LocalizedFileNames]\r\n中文 file.bin=Old\r\n", Encoding.Unicode);
            File.SetAttributes(ini, FileAttributes.Hidden | FileAttributes.System);
            DateTime timestamp = File.GetLastWriteTimeUtc(file);
            byte[] originalIni = File.ReadAllBytes(ini);
            string changed = ops.Execute("Test.Edit", new[] { file, ini }, () =>
            {
                File.WriteAllText(file, "changed");
                File.SetAttributes(ini, FileAttributes.Normal);
                File.WriteAllText(ini, "changed ini");
            });
            Check(FileOperations.Inspect(changed).Before.Length == 2 && FileOperations.Status(changed) == "Completed", "durable multi-file snapshot and receipt");
            string resultPath = changed + ".result.json";
            byte[] originalResult = File.ReadAllBytes(resultPath);
            void SetResult(byte[] data)
            {
                File.WriteAllBytes(resultPath, data);
                File.WriteAllText(resultPath + ".sha256", Convert.ToHexString(SHA256.HashData(data)));
            }
            var result = JsonSerializer.Deserialize<FileOperations.Result>(originalResult)!;
            result.State = "Prepared";
            byte[] preparing = JsonSerializer.SerializeToUtf8Bytes(result);
            File.WriteAllText(resultPath + ".sha256", Convert.ToHexString(SHA256.HashData(preparing)) + "\n"
                + Convert.ToHexString(SHA256.HashData(originalResult)));
            Check(FileOperations.Status(changed) == "Completed", "transitional checksums verify the published receipt");
            File.WriteAllBytes(resultPath, preparing);
            Check(FileOperations.Status(changed) == "Prepared", "transitional checksums retain the previous receipt during an interrupted publication");
            File.AppendAllText(resultPath, " ");
            Check(FileOperations.Status(changed) == "Unknown", "transitional checksums reject an unrelated receipt");
            SetResult(preparing);
            Reject<InvalidDataException>(() => ops.Restore(changed));
            Check(!FileOperations.CanRestore(changed) && File.ReadAllText(file) == "changed",
                "an incomplete receipt cannot authorize a restore even with an after-list");
            SetResult(originalResult);
            string restored = ops.Restore(changed);
            Check(File.ReadAllBytes(file).SequenceEqual(original) && File.ReadAllBytes(ini).SequenceEqual(originalIni), "binary bytes and original INI encoding restored");
            Check(File.GetLastWriteTimeUtc(file) == timestamp && File.GetAttributes(ini).HasFlag(FileAttributes.System), "timestamps and attributes restored");
            string? repeated = ops.Restore(changed);
            Check(repeated == null, "repeated restore does not write");
            var resultMessage = typeof(FileOperations).Assembly.GetType("ContextMenuX.Controls.FileHistoryDialog", true)!
                .GetMethod("ResultMessage", BindingFlags.Static | BindingFlags.NonPublic)!;
            Check(((string)resultMessage.Invoke(null, new object?[] { repeated })!).Contains("未写入")
                && ((string)resultMessage.Invoke(null, new object[] { restored })!).Contains("恢复完成"),
                "file history distinguishes an already matched snapshot from a completed write");
            string created = Path.Combine(fixture, "created.bin");
            string creation = ops.Execute("Test.Create", new[] { created }, () => File.WriteAllText(created, "new"));
            ops.Restore(creation);
            Check(!File.Exists(created), "creation can be undone without deleting parent directory");
            string moved = Path.Combine(fixture, "moved.bin");
            string move = ops.Execute("Test.Move", new[] { file, moved }, () => File.Move(file, moved));
            ops.Restore(move);
            Check(File.Exists(file) && !File.Exists(moved), "move restored to original name");
            string deletion = ops.Execute("Test.Delete", new[] { file }, () => File.Delete(file));
            ops.Restore(deletion);
            Check(File.ReadAllBytes(file).SequenceEqual(original), "deleted file recovered");
            string conflict = ops.Execute("Test.Conflict", new[] { file }, () => File.WriteAllText(file, "app"));
            File.WriteAllText(file, "external");
            Reject<IOException>(() => ops.Restore(conflict));
            Check(File.ReadAllText(file) == "external", "external changes block overwrite");
            string extracted = Path.Combine(fixture, "extracted");
            ops.Extract(conflict, extracted);
            Check(File.ReadAllBytes(Path.Combine(extracted, "01", Path.GetFileName(file))).SequenceEqual(original) && File.Exists(Path.Combine(extracted, "SOURCE.json")), "extraction writes original bytes and source mapping into a new directory");
            Reject<IOException>(() => ops.Extract(conflict, extracted));
            string beforeFailure = File.ReadAllText(file);
            var failure = Reject<FileOperationException>(() => ops.Execute("Test.Partial", new[] { file, moved }, () =>
            { File.WriteAllText(file, "partial"); File.WriteAllText(moved, "partial new"); throw new IOException("injected"); }));
            Check(FileOperations.Status(failure.BackupPath) == "Failed", "partial operation retains failure receipt");
            ops.Restore(failure.BackupPath);
            Check(File.ReadAllText(file) == beforeFailure && !File.Exists(moved), "partial operation recovers original file set");
            string malformed = Path.Combine(fixture, "damaged.files.json");
            File.Copy(conflict, malformed);
            File.Copy(conflict + ".sha256", malformed + ".sha256");
            File.AppendAllText(malformed, " ");
            Reject<InvalidDataException>(() => ops.Restore(malformed));
            Check(File.ReadAllText(file) == beforeFailure, "damaged snapshot rejected before writes");
            bool actionCalled = false;
            Reject<NotSupportedException>(() => ops.Execute("Test.Directory", new[] { fixture }, () => actionCalled = true));
            Reject<ArgumentException>(() => ops.Execute("Test.Stream", new[] { file + ":stream" }, () => actionCalled = true));
            Check(!actionCalled, "directories and alternate data streams refused before action");
            Reject<InvalidDataException>(() => ops.Execute("Invalid UTF16 \ud800", new[] { file }, () => actionCalled = true));
            Check(!actionCalled, "non-roundtrippable metadata rejected before action");
            string blocked = Path.Combine(fixture, "backup-blocker");
            File.WriteAllText(blocked, "file");
            Reject<IOException>(() => new FileOperations(blocked).Execute("Test.BackupFailure", new[] { file }, () => actionCalled = true));
            Check(!actionCalled, "backup failure prevents action");
            var changedBeforeAction = new ExternalChangeOperations(ops.BackupDirectory);
            var preflightError = Reject<FileOperationException>(() => changedBeforeAction.Execute("Test.PreflightChange", new[] { file }, () => actionCalled = true));
            Check(!actionCalled && File.ReadAllText(file) == "external before action", "external change detected at preflight prevents action");
            Reject<InvalidDataException>(() => ops.Restore(preflightError.BackupPath));
            Check(!FileOperations.CanRestore(preflightError.BackupPath), "preflight refusal does not misclassify external state as application output");
            string originalForFault = File.ReadAllText(file);
            byte[] iniForFault = File.ReadAllBytes(ini);
            string restoreFault = ops.Execute("Test.RestoreFault", new[] { file, ini }, () =>
            { File.WriteAllText(file, "changed for restore fault"); File.SetAttributes(ini, FileAttributes.Normal); File.WriteAllText(ini, "changed"); });
            var restoreError = Reject<FileOperationException>(() => new FailingRestore(ops.BackupDirectory).Restore(restoreFault));
            Check(FileOperations.Status(restoreError.BackupPath) == "Failed", "interrupted recovery itself retains a checked failure snapshot");
            ops.Restore(restoreError.BackupPath);
            ops.Restore(restoreFault);
            Check(File.ReadAllText(file) == originalForFault && File.ReadAllBytes(ini).SequenceEqual(iniForFault), "interrupted recovery can be undone then retried after state verification");
            File.AppendAllText(conflict + ".result.json", " ");
            Reject<InvalidDataException>(() => ops.Restore(conflict));
            Check(FileOperations.Status(conflict) == "Unknown", "damaged after-state receipt does not claim recoverability");
            ops.Extract(conflict, Path.Combine(fixture, "extracted-without-receipt"));
            Check(Directory.Exists(Path.Combine(fixture, "extracted-without-receipt")), "original data can be extracted when after-state receipt is damaged");
            string link = Path.Combine(fixture, "test.lnk");
            string target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "notepad.exe");
            using(var shortcut = new ShellLink(link)) { shortcut.TargetPath = target; shortcut.Arguments = "/a /b"; shortcut.Save(); }
            string noArgumentsLink = Path.Combine(fixture, "no-arguments.lnk");
            using(var shortcut = new ShellLink(noArgumentsLink)) { shortcut.TargetPath = target; shortcut.Save(); }
            string nativeTarget;
            using(var shortcut = new ShellLink(noArgumentsLink)) nativeTarget = shortcut.TargetPath;
            MethodInfo updateWinX = generalize.DeclaringType!.GetMethod("HashLnk")!;
            updateWinX.Invoke(null, new object[] { noArgumentsLink });
            using(var shortcut = new ShellLink(noArgumentsLink))
                Check(!string.IsNullOrWhiteSpace(nativeTarget) && shortcut.TargetPath == nativeTarget && string.IsNullOrEmpty(shortcut.Arguments),
                    "Native WinX property write works for a shortcut without arguments");
            string invalidLink = Path.Combine(fixture, "invalid.lnk");
            byte[] invalidLinkBytes = Encoding.UTF8.GetBytes("Not a shortcut fixture");
            File.WriteAllBytes(invalidLink, invalidLinkBytes);
            var rejectedLink = Reject<TargetInvocationException>(() => updateWinX.Invoke(null, new object[] { invalidLink }));
            Check(rejectedLink.InnerException is System.Runtime.InteropServices.COMException or IOException
                && File.ReadAllBytes(invalidLink).SequenceEqual(invalidLinkBytes),
                "Invalid shortcuts fail before native WinX property commit");
            byte[] beforeLink = File.ReadAllBytes(link);
            string linkEdit = ops.Execute("Test.Shortcut", new[] { link }, () =>
            { using var shortcut = new ShellLink(link); shortcut.Arguments = "\"中文 参数\""; shortcut.WorkingDirectory = fixture; shortcut.Save(); });
            using(var shortcut = new ShellLink(link)) Check(shortcut.Arguments == "\"中文 参数\"", "real COM shortcut edit saved");
            ops.Restore(linkEdit);
            Check(File.ReadAllBytes(link).SequenceEqual(beforeLink), "shortcut binary recovered exactly");
            Assembly assembly = typeof(FileOperations).Assembly;
            assembly.GetType("ContextMenuX.Methods.AppString", true)!.GetMethod("LoadStrings")!.Invoke(null, null);
            Type sendTo = assembly.GetType("ContextMenuX.Controls.SendToItem", true)!;
            using(var item = (Control)Activator.CreateInstance(sendTo, new object[] { link })!)
            {
                sendTo.GetProperty("ItemText")!.SetValue(item, "名称 中文");
                Check((string)sendTo.GetProperty("ItemText")!.GetValue(item)! == "名称 中文", "actual SendTo name updates desktop.ini");
                sendTo.GetProperty("ItemVisible")!.SetValue(item, false);
                Check(File.GetAttributes(link).HasFlag(FileAttributes.Hidden), "actual SendTo visibility writes file attributes");
                sendTo.GetProperty("ItemVisible")!.SetValue(item, true);
                sendTo.GetMethod("DeleteMe")!.Invoke(item, null);
                Check(!File.Exists(link), "actual SendTo delete removes shortcut");
            }
            Type config = assembly.GetType("ContextMenuX.Methods.AppConfig", true)!;
            string uiBackups = Path.Combine((string)config.GetField("BackupDir")!.GetValue(null)!, "FileOperations");
            string FindBackup(string operation, string source) => Directory.GetFiles(uiBackups, "*.files.json")
                .Select(f => (File: f, Info: FileOperations.Inspect(f)))
                .Where(pair => pair.Info.Operation == operation && pair.Info.Before.Any(state => state.Path == source))
                .OrderByDescending(pair => pair.Info.CreatedUtc).First().File;
            string deleteBackup = FindBackup("SendTo.Delete", link);
            new FileOperations(uiBackups).Restore(deleteBackup);
            Check(File.Exists(link) && File.ReadAllBytes(link).SequenceEqual(beforeLink), "actual SendTo deletion snapshot recovers shortcut and INI");
            string groupPath = Path.Combine(fixture, "Group1");
            Directory.CreateDirectory(groupPath);
            string firstLink = Path.Combine(groupPath, "01 - First.lnk"), secondLink = Path.Combine(groupPath, "02 - Second.lnk");
            File.Copy(link, firstLink); File.Copy(link, secondLink);
            File.WriteAllText(Path.Combine(groupPath, "desktop.ini"), "[LocalizedFileNames]\r\n01 - First.lnk=First localized\r\n", Encoding.Unicode);
            Type winx = assembly.GetType("ContextMenuX.Controls.WinXItem", true)!;
            using(var list = (Control)Activator.CreateInstance(assembly.GetType("ContextMenuX.Controls.WinXList", true)!, true)!)
            using(var group = (Control)Activator.CreateInstance(assembly.GetType("ContextMenuX.Controls.WinXGroupItem", true)!, new object[] { groupPath })!)
            using(var first = (Control)Activator.CreateInstance(winx, new object[] { firstLink, group })!)
            using(var second = (Control)Activator.CreateInstance(winx, new object[] { secondLink, group })!)
            {
                list.Controls.AddRange(new[] { group, first, second });
                winx.GetMethod("MoveItem", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(second, new object[] { true });
                string firstMoved = (string)winx.GetProperty("FilePath")!.GetValue(first)!;
                string secondMoved = (string)winx.GetProperty("FilePath")!.GetValue(second)!;
                Check(Path.GetFileName(secondMoved).StartsWith("01") && Path.GetFileName(firstMoved).StartsWith("02"), "actual last WinX item can move up");
                Check(new IniWriter(Path.Combine(groupPath, "desktop.ini")).GetValue("LocalizedFileNames", Path.GetFileName(firstMoved)) == "First localized", "WinX reorder preserves the other localized name when current name is empty");
                new FileOperations(uiBackups).Restore(FindBackup("WinX.Reorder", firstLink));
                Check(File.Exists(firstLink) && File.Exists(secondLink) && !File.Exists(firstMoved) && !File.Exists(secondMoved), "WinX reorder snapshot restores both paths and INI");
                winx.GetProperty("FilePath")!.SetValue(first, firstLink);
                winx.GetProperty("FilePath")!.SetValue(second, secondLink);
                byte[] winxBefore = File.ReadAllBytes(firstLink);
                string winxIni = Path.Combine(groupPath, "desktop.ini");
                byte[] previousIni = File.ReadAllBytes(winxIni);
                var previousAttributes = File.GetAttributes(firstLink);
                int previousReceipts = Directory.GetFiles(uiBackups, "*.files.json").Length;
                var invalidName = Reject<TargetInvocationException>(() => winx.GetProperty("ItemText")!.SetValue(first, "First\nSecond"));
                Check(invalidName.InnerException is ArgumentException && File.ReadAllBytes(firstLink).SequenceEqual(winxBefore)
                    && File.ReadAllBytes(winxIni).SequenceEqual(previousIni) && File.GetAttributes(firstLink) == previousAttributes
                    && Directory.GetFiles(uiBackups, "*.files.json").Length == previousReceipts,
                    "Invalid WinX names leave shortcut bytes, attributes and history untouched");
                winx.GetProperty("ItemText")!.SetValue(first, "WinX renamed 中文");
                using(var reloaded = new ShellLink(firstLink)) Check(reloaded.Description == "WinX renamed 中文", "actual WinX name saves shortcut and hash");
                new FileOperations(uiBackups).Restore(FindBackup("WinX.Name", firstLink));
                Check(File.ReadAllBytes(firstLink).SequenceEqual(winxBefore), "WinX name snapshot restores original shortcut bytes");
                winx.GetProperty("FilePath")!.SetValue(first, firstLink);
                winx.GetMethod("DeleteMe")!.Invoke(first, null);
                new FileOperations(uiBackups).Restore(FindBackup("WinX.Delete", firstLink));
                Check(File.ReadAllBytes(firstLink).SequenceEqual(winxBefore), "actual WinX deletion can be recovered");
                ((ShellLink)winx.GetProperty("ShellLink")!.GetValue(first)!).Dispose();
                ((ShellLink)winx.GetProperty("ShellLink")!.GetValue(second)!).Dispose();
            }
            Type dialogType = assembly.GetType("ContextMenuX.Controls.FileHistoryDialog", true)!;
            var hashes = Directory.GetFiles(ops.BackupDirectory).ToDictionary(f => f, f => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f))));
            using(var dialog = (Form)Activator.CreateInstance(dialogType, new object[] { ops.BackupDirectory })!)
            {
                dialog.Show(); Application.DoEvents();
                var list = (ListView)dialogType.GetField("history", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(dialog)!;
                Check(list.Items.Count > 0, "file history renders real generated snapshots");
                if(renderDirectory != null)
                {
                    Directory.CreateDirectory(renderDirectory);
                    using var bitmap = new Bitmap(dialog.Width, dialog.Height);
                    dialog.DrawToBitmap(bitmap, new Rectangle(Point.Empty, dialog.Size));
                    bitmap.Save(Path.Combine(renderDirectory, "file-history.png"), ImageFormat.Png);
                }
                dialog.Close();
            }
            Check(hashes.All(pair => pair.Value == Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(pair.Key)))) , "viewing history leaves snapshots and receipts unchanged");
            EnhanceScriptSmoke.Run(fixture, assembly, Check);
            File.WriteAllText(Path.Combine(output, "result.json"), JsonSerializer.Serialize(new { Success = true, Checks = checks, Fixture = fixture }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine($"File safety OK: {checks} checks; only dedicated file fixtures were changed.");
        }
        finally
        {
            File.WriteAllText(Path.Combine(output, "fixture.json"), JsonSerializer.Serialize(new { Fixture = fixture, Checks = checks }));
        }
    }
    sealed class FailingRestore : FileOperations
    {
        internal FailingRestore(string backups) : base(backups) { }
        protected override void RestoreFile(FileState state) { base.RestoreFile(state); throw new IOException("Injected recovery interruption."); }
    }
    sealed class ExternalChangeOperations : FileOperations
    {
        int captures;
        internal ExternalChangeOperations(string backups) : base(backups) { }
        protected override FileState Capture(string path)
        {
            if(++captures == 2) File.WriteAllText(path, "external before action");
            return base.Capture(path);
        }
    }
}
