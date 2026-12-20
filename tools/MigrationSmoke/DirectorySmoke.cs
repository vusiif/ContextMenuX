using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;
using ContextMenuX.Methods;

internal static class DirectorySmoke
{
    internal static void Run(string? renderDirectory)
    {
        string output = Path.Combine(AppContext.BaseDirectory, "directory-safety-results");
        Directory.CreateDirectory(output);
        string fixture = Path.Combine(output, "fixture-" + Guid.NewGuid().ToString("N"));
        string scope = Path.Combine(fixture, "Scope"), template = Path.Combine(fixture, "Template");
        Directory.CreateDirectory(scope); Directory.CreateDirectory(template);
        string profile = Path.Combine(output, "profile");
        Environment.SetEnvironmentVariable("APPDATA", profile);
        Environment.SetEnvironmentVariable("LOCALAPPDATA", profile);
        var ops = new FileOperations(Path.Combine(output, "backups"));
        int checks = 0;
        void Check(bool valid, string message) { if(!valid) throw new InvalidOperationException(message); checks++; Console.WriteLine("PASS directory: " + message); }
        T Reject<T>(Action action) where T : Exception
        { try { action(); } catch(T error) { return error; } throw new InvalidOperationException("Expected " + typeof(T).Name); }
        string root = Path.Combine(scope, "Group1"), renamed = Path.Combine(scope, "Renamed");
        Directory.CreateDirectory(Path.Combine(root, "Empty"));
        Directory.CreateDirectory(Path.Combine(root, "Nested"));
        File.WriteAllText(Path.Combine(root, "Nested", "中文.txt"), "Original 中文", Encoding.Unicode);
        File.WriteAllText(Path.Combine(root, "desktop.ini"), "[LocalizedFileNames]\r\nfixture=Name", Encoding.Unicode);
        File.SetAttributes(Path.Combine(root, "desktop.ini"), FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReadOnly);
        File.SetAttributes(root, FileAttributes.Directory | FileAttributes.ReadOnly);
        File.WriteAllText(Path.Combine(output, "result.json"), JsonSerializer.Serialize(new { Success = false, Fixture = fixture }));
        try
        {
            string original = Tree(root);
            var nestedBackups = new FileOperations(Path.Combine(root, "Backups") + "\\");
            Reject<InvalidOperationException>(() => nestedBackups.DeleteDirectory(scope + "\\", root + "\\"));
            Check(Tree(root) == original, "A directory operation cannot include its backup folder with trailing separators");
            Reject<InvalidDataException>(() => ops.MoveDirectory(Path.GetPathRoot(scope)!, root, renamed));
            string move = ops.MoveDirectory(scope + "\\", root + "\\", renamed + "\\");
            Check(!Directory.Exists(root) && Tree(renamed) == original, "bounded group move preserves files, empty directories and metadata");
            ops.Restore(move);
            Check(Directory.Exists(root) && !Directory.Exists(renamed) && Tree(root) == original, "group rename can be restored through native directory move");
            string attributes = ops.SetDirectoryAttributes(scope, root, File.GetAttributes(root) | FileAttributes.Hidden);
            Check(File.GetAttributes(root).HasFlag(FileAttributes.Hidden), "directory hidden attribute saved");
            ops.Restore(attributes);
            Check(Tree(root) == original, "directory attribute recovery preserves descendants");
            string deletion = ops.DeleteDirectory(scope, root);
            Check(!Directory.Exists(root) && FileOperations.Inspect(deletion).SchemaVersion == 2, "directory deletion saves versioned bounded tree snapshot");
            ops.Restore(deletion);
            Check(Tree(root) == original, "deleted directory, readonly INI and empty descendants recovered");
            Check(ops.Restore(deletion) == null, "repeated tree restore is a no-op");
            Directory.CreateDirectory(Path.Combine(template, "Empty template"));
            File.WriteAllText(Path.Combine(template, "Default.txt"), "default");
            Directory.CreateDirectory(Path.Combine(template, "Nested"));
            File.WriteAllText(Path.Combine(template, "Nested", "中文.txt"), "Template 中文", Encoding.UTF8);
            File.WriteAllText(Path.Combine(template, "desktop.ini"), "[LocalizedFileNames]\r\ndefault=Template", Encoding.Unicode);
            string templateBefore = Tree(template);
            string replacement = ops.ReplaceDirectory(scope, root, template);
            Check(Tree(root) == templateBefore && Tree(template) == templateBefore, "restore-default applies full template and keeps source unchanged");
            ops.Restore(replacement);
            Check(Tree(root) == original, "restore-default can recover prior user tree");
            string typeTemplate = Path.Combine(fixture, "TypeTemplate");
            Directory.CreateDirectory(Path.Combine(typeTemplate, "desktop.ini"));
            File.WriteAllText(Path.Combine(typeTemplate, "desktop.ini", "inside.txt"), "nested");
            string typed = ops.ReplaceDirectory(scope, root, typeTemplate);
            Check(Directory.Exists(Path.Combine(root, "desktop.ini")), "file to directory replacement supported");
            ops.Restore(typed);
            Check(Tree(root) == original, "type replacement restores original file and tree");
            string groupNew = Path.Combine(scope, "CreatedGroup");
            string creation = ops.CreateWinXGroup(scope, groupNew);
            Check(File.Exists(Path.Combine(groupNew, "desktop.ini")) && File.GetAttributes(groupNew).HasFlag(FileAttributes.ReadOnly), "WinX group creation records directory and INI");
            File.WriteAllText(Path.Combine(groupNew, "external.txt"), "keep");
            Reject<IOException>(() => ops.Restore(creation));
            Check(File.Exists(Path.Combine(groupNew, "external.txt")), "external child prevents whole-tree overwrite");
            File.Delete(Path.Combine(groupNew, "external.txt"));
            string creationAfterExternalRemoved = ops.SetDirectoryAttributes(scope, groupNew, File.GetAttributes(groupNew));
            Check(creationAfterExternalRemoved == null, "unchanged directory attributes do not write");
            string cleanGroup = Path.Combine(scope, "CleanCreatedGroup");
            string cleanCreation = ops.CreateWinXGroup(scope, cleanGroup);
            ops.Restore(cleanCreation);
            Check(!Directory.Exists(cleanGroup) && Directory.Exists(scope), "new group creation can be undone without removing its parent");
            string sendScope = Path.Combine(fixture, "SendToFixture");
            Directory.CreateDirectory(sendScope);
            File.WriteAllText(Path.Combine(sendScope, "User.txt"), "user data");
            string sendBefore = Tree(sendScope);
            string sendDefault = ops.ReplaceDirectory(sendScope, sendScope, template);
            ops.Restore(sendDefault);
            Check(Tree(sendScope) == sendBefore, "whole SendTo-style scope restore-default preserves recoverable user content");
            string deepRoot = Path.Combine(scope, "TooDeep"), deepLeaf = deepRoot;
            for(int depth = 0; depth < 17; depth++) deepLeaf = Path.Combine(deepLeaf, "d");
            Directory.CreateDirectory(deepLeaf);
            Reject<IOException>(() => ops.DeleteDirectory(scope, deepRoot));
            Check(Directory.Exists(deepLeaf), "directory depth limit rejects deletion before mutation");
            string export = Path.Combine(fixture, "Extracted");
            ops.Extract(deletion, export);
            Check(Directory.Exists(Path.Combine(export, "01", "Empty")) && File.Exists(Path.Combine(export, "01", "Nested", "中文.txt")), "tree extraction preserves empty directories and relative hierarchy");
            Reject<InvalidDataException>(() => ops.DeleteDirectory(scope, fixture));
            Reject<InvalidDataException>(() => ops.DeleteDirectory(Path.GetPathRoot(scope)!, root));
            Reject<InvalidDataException>(() => ops.MoveDirectory(scope, root, Path.Combine(root, "Child")));
            Reject<IOException>(() => ops.MoveDirectory(scope, root, groupNew));
            Reject<ArgumentException>(() => ops.DeleteDirectory(scope, Path.Combine(scope, ".. ", "Outside")));
            Check(Tree(root) == original, "outside scope, drive root, overlap and destination conflicts leave source untouched");
            var failing = new InterruptedDirectoryOps(ops.BackupDirectory);
            var interrupted = Reject<FileOperationException>(() => failing.SetDirectoryAttributes(scope, root, File.GetAttributes(root) | FileAttributes.Hidden));
            Check(!FileOperations.CanRestore(interrupted.BackupPath) && FileOperations.Status(interrupted.BackupPath) == "Failed", "interrupted tree refuses automatic in-place recovery");
            Check(File.ReadAllText(Path.Combine(root, "external-created.txt")) == "preserve external file", "partial failure retains unexpected files instead of cleaning the tree");
            string failureCopy = Path.Combine(fixture, "FailureCopy");
            ops.Extract(interrupted.BackupPath, failureCopy);
            Check(File.Exists(Path.Combine(failureCopy, "01", "desktop.ini")) && File.ReadAllText(Path.Combine(failureCopy, "01", "Nested", "中文.txt")) == "Original 中文", "interrupted directory operation retains recoverable original data");
            // Actual menu cancellation and group operations, using only a process-local profile.
            Assembly assembly = typeof(FileOperations).Assembly;
            assembly.GetType("ContextMenuX.Methods.AppString", true)!.GetMethod("LoadStrings")!.Invoke(null, null);
            string winxRoot = Path.Combine(profile, "Microsoft", "Windows", "WinX");
            string uiGroupPath = Path.Combine(winxRoot, "Group1");
            Directory.CreateDirectory(uiGroupPath);
            string link = Path.Combine(uiGroupPath, "01 - Tool.lnk");
            using(var shortcut = new ShellLink(link)) { shortcut.TargetPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "notepad.exe"); shortcut.Save(); }
            Type groupType = assembly.GetType("ContextMenuX.Controls.WinXGroupItem", true)!;
            Type itemType = assembly.GetType("ContextMenuX.Controls.WinXItem", true)!;
            using(var list = (Control)Activator.CreateInstance(assembly.GetType("ContextMenuX.Controls.WinXList", true)!, true)!)
            using(var group = (Control)Activator.CreateInstance(groupType, new object[] { uiGroupPath })!)
            using(var item = (Control)Activator.CreateInstance(itemType, new object[] { link, group })!)
            {
                list.Controls.AddRange(new[] { group, item });
                string groupBeforeCancel = Tree(uiGroupPath);
                groupType.GetProperty("ConfirmDelete", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(group, (Func<bool>)(() => false));
                var deleteMenu = (ToolStripMenuItem)groupType.GetProperty("TsiDeleteMe")!.GetValue(group)!;
                deleteMenu.PerformClick();
                Check(Directory.Exists(uiGroupPath) && Tree(uiGroupPath) == groupBeforeCancel && list.Controls.Contains(group) && list.Controls.Contains(item), "cancelled real group deletion retains files and both UI rows");
                groupType.GetProperty("ItemText")!.SetValue(group, "RenamedUI.v2");
                string updatedLink = (string)itemType.GetProperty("FilePath")!.GetValue(item)!;
                Check(File.Exists(updatedLink) && updatedLink.Contains("RenamedUI.v2") && (string)groupType.GetProperty("ItemText")!.GetValue(group)! == "RenamedUI.v2", "real group rename preserves dotted names and updates child shortcut paths");
                groupType.GetProperty("ItemVisible")!.SetValue(group, false);
                Check(Directory.Exists(Path.Combine(winxRoot, "RenamedUI.v2")) && File.GetAttributes(Path.Combine(winxRoot, "RenamedUI.v2")).HasFlag(FileAttributes.Hidden), "real group visibility is guarded");
                groupType.GetProperty("ConfirmDelete", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(group, (Func<bool>)(() => true));
                deleteMenu.PerformClick();
                Check(!Directory.Exists(Path.Combine(winxRoot, "RenamedUI.v2")) && !list.Controls.Contains(group) && !list.Controls.Contains(item), "confirmed real group deletion removes matching UI rows after success");
            }
            Type dialogType = assembly.GetType("ContextMenuX.Controls.FileHistoryDialog", true)!;
            using(var dialog = (Form)Activator.CreateInstance(dialogType, new object[] { ops.BackupDirectory })!)
            {
                dialog.Show(); Application.DoEvents();
                var entries = (ListView)dialogType.GetField("history", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(dialog)!;
                foreach(ListViewItem entry in entries.Items) entry.Selected = string.Equals(entry.Tag as string, interrupted.BackupPath, StringComparison.Ordinal);
                Application.DoEvents();
                var restoreButton = (Button)dialogType.GetField("restore", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(dialog)!;
                var extractButton = (Button)dialogType.GetField("extract", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(dialog)!;
                Check(!restoreButton.Enabled && extractButton.Enabled, "directory failure history disables in-place recovery but enables extraction");
                if(renderDirectory != null)
                {
                    Directory.CreateDirectory(renderDirectory);
                    using var bitmap = new Bitmap(dialog.Width, dialog.Height);
                    dialog.DrawToBitmap(bitmap, new Rectangle(Point.Empty, dialog.Size));
                    bitmap.Save(Path.Combine(renderDirectory, "directory-history.png"), ImageFormat.Png);
                }
                dialog.Close();
            }
            File.WriteAllText(Path.Combine(output, "result.json"), JsonSerializer.Serialize(new { Success = true, Checks = checks, Fixture = fixture }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine($"Directory safety OK: {checks} checks; dedicated directory/profile fixtures only.");
        }
        finally { File.WriteAllText(Path.Combine(output, "fixture.json"), JsonSerializer.Serialize(new { Fixture = fixture, Checks = checks })); }
    }
    static string Tree(string root)
    {
        var paths = Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories).Append(root).OrderBy(p => p, StringComparer.OrdinalIgnoreCase);
        return string.Join("\n", paths.Select(p => Path.GetRelativePath(root, p) + ":" + File.GetAttributes(p) + ":" + File.GetCreationTimeUtc(p).Ticks + ":" + File.GetLastWriteTimeUtc(p).Ticks
            + (File.Exists(p) ? ":" + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))) : "")));
    }
    sealed class InterruptedDirectoryOps : FileOperations
    {
        internal InterruptedDirectoryOps(string backups) : base(backups) { }
        protected override void ApplyDirectoryPlan(FileState[] before, FileState[] desired)
        {
            var firstFile = before.First(f => f.Exists && !f.IsDirectory);
            File.SetAttributes(firstFile.Path, FileAttributes.Normal);
            File.WriteAllText(firstFile.Path, "partially changed");
            string root = before.Where(f => f.Exists && f.IsDirectory).OrderBy(f => f.Path.Length).First().Path;
            File.WriteAllText(Path.Combine(root, "external-created.txt"), "preserve external file");
            throw new IOException("Injected directory failure after partial mutation.");
        }
    }
}
