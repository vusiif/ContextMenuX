using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Forms;
using ContextMenuX.Methods;
using Microsoft.Win32;

internal static class HistorySmoke
{
    internal static void Run(string? renderDirectory)
    {
        string fixture = Path.Combine(AppContext.BaseDirectory, "history-fixture-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(fixture);
        string profile = Path.Combine(AppContext.BaseDirectory, "history-profile");
        Directory.CreateDirectory(profile);
        Environment.SetEnvironmentVariable("APPDATA", profile);
        Environment.SetEnvironmentVariable("LOCALAPPDATA", profile);
        int checks = 0;
        void Check(bool condition, string message)
        {
            if(!condition) throw new InvalidOperationException("History check failed: " + message);
            checks++;
        }
        try
        {
            string Create(string name, string operation, RegistryView view)
            {
                string file = Path.Combine(fixture, name + ".registry.json");
                byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new RegistryTreeOperations.Backup
                {
                    Operation = operation, Source = @"HKEY_CURRENT_USER\Software\ContextMenuX.Tests\HistoryFixture",
                    Destination = @"HKEY_CURRENT_USER\Software\ContextMenuX.Tests\OtherFixture", View = view,
                    Tree = new RegistryTreeOperations.Tree()
                });
                File.WriteAllBytes(file, bytes);
                File.WriteAllText(file + ".sha256", Convert.ToHexString(SHA256.HashData(bytes)));
                return file;
            }
            string move = Create("03-move", "Move", RegistryView.Registry32);
            File.WriteAllText(move + ".state.json", "{\"State\":\"Completed\",\"Error\":null}");
            RegistryBackupInfo info = RegistryTreeOperations.InspectBackup(move);
            Check(info.Operation == "Move" && info.State == "Completed" && info.View == RegistryView.Registry32, "metadata and view are preserved");
            string deleted = Create("02-delete", "Delete", RegistryView.Registry64);
            Check(RegistryTreeOperations.InspectBackup(deleted).State == "Unknown", "missing state is unknown");
            File.WriteAllText(deleted + ".state.json", "{\"State\":\"Prepared\"}");
            Check(RegistryTreeOperations.InspectBackup(deleted).State == "Prepared", "prepared is not completed");
            string failed = Create("01-failed", "Copy", RegistryView.Registry64);
            File.WriteAllText(failed + ".state.json", "{\"State\":\"Failed\",\"Error\":\"fixture failure\"}");
            Check(RegistryTreeOperations.InspectBackup(failed).Error == "fixture failure", "error is visible");
            string invalidState = Create("00-state", "Copy", RegistryView.Registry64);
            File.WriteAllText(invalidState + ".state.json", "{");
            Check(RegistryTreeOperations.InspectBackup(invalidState).State == "Unknown"
                && RegistryTreeOperations.InspectBackup(invalidState).Error != null, "damaged state does not claim success");
            string corrupt = Create("04-corrupt", "Delete", RegistryView.Registry64);
            File.AppendAllText(corrupt, " ");
            bool refused = false;
            try { RegistryTreeOperations.InspectBackup(corrupt); }
            catch(InvalidDataException) { refused = true; }
            Check(refused, "snapshot checksum is enforced");
            string CreateValue(string name, bool hadOriginal)
            {
                string file = Path.Combine(fixture, name + ".registry.json");
                var backup = new RegistryTreeOperations.Backup
                {
                    SchemaVersion = 2, SnapshotKind = "Value", ValueName = "", Operation = "SetValue",
                    Source = @"HKEY_CURRENT_USER\Software\ContextMenuX.Tests\HistoryFixture", View = RegistryView.Registry64,
                    KeyExistedBefore = true, Tree = new RegistryTreeOperations.Tree(),
                    AfterValue = new RegistryTreeOperations.Value { Name = "", Kind = RegistryValueKind.String, Data = JsonSerializer.SerializeToElement("new") }
                };
                if(hadOriginal) backup.Tree.Values.Add(new RegistryTreeOperations.Value { Name = "", Kind = RegistryValueKind.String, Data = JsonSerializer.SerializeToElement("old") });
                byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(backup);
                File.WriteAllBytes(file, bytes);
                File.WriteAllText(file + ".sha256", Convert.ToHexString(SHA256.HashData(bytes)));
                return file;
            }
            string valueEdit = CreateValue("00-value-edit", true);
            string valueCreate = CreateValue("00-value-new", false);
            string CreateMenuRecord(string name, bool completed)
            {
                string file = Path.Combine(fixture, name + ".registry.json");
                var plan = new RegistryTreeOperations.Backup { SchemaVersion = 3, SnapshotKind = "CreatedTree", Operation = "CreateTree",
                    Source = @"HKEY_CURRENT_USER\Software\ContextMenuX.Tests\HistoryMenu", View = RegistryView.Registry64,
                    Tree = RegistryTreeOperations.CreateMenuPlan("Fixture", "notepad.exe", false) };
                void Save(string target, RegistryTreeOperations.Backup value)
                {
                    byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(value);
                    File.WriteAllBytes(target, bytes);
                    File.WriteAllText(target + ".sha256", Convert.ToHexString(SHA256.HashData(bytes)));
                }
                Save(file, plan);
                if(completed) Save(file + ".created.json", new RegistryTreeOperations.Backup { Source = plan.Source, View = plan.View, Tree = plan.Tree,
                    RelatedFileBackup = Path.Combine(fixture, "related-fixture.files.json") });
                return file;
            }
            string createdMenu = CreateMenuRecord("00-created-completed", true);
            string incompleteMenu = CreateMenuRecord("00-created-incomplete", false);
            var before = Directory.GetFiles(fixture).ToDictionary(f => f, f => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f))));
            Assembly assembly = typeof(RegistryTreeOperations).Assembly;
            assembly.GetType("ContextMenuX.Methods.AppString", true)!.GetMethod("LoadStrings")!.Invoke(null, null);
            Type type = assembly.GetType("ContextMenuX.Controls.RegistryHistoryDialog", true)!;
            using(var form = (Form)Activator.CreateInstance(type, new object[] { fixture })!)
            {
                form.Show();
                Application.DoEvents();
                var history = (ListView)type.GetField("history", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;
                var restore = (Button)type.GetField("restore", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;
                var original = (Button)type.GetField("restoreOriginal", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;
                Check(history.Items.Count == 9, "tree, value and creation entries including damaged snapshot are displayed");
                void Select(string file)
                {
                    foreach(ListViewItem entry in history.Items) entry.Selected = false;
                    foreach(ListViewItem entry in history.Items)
                        if(entry.Tag is RegistryBackupInfo valid && valid.FilePath == file) entry.Selected = true;
                    Application.DoEvents();
                }
                Check(!restore.Enabled && !original.Enabled, "damaged snapshot has no restore actions");
                Select(move);
                Check(restore.Enabled && original.Enabled, "move snapshot offers original or new target");
                Select(failed);
                Check(restore.Enabled && !original.Enabled, "copy snapshot does not offer original-target restore");
                Select(deleted);
                Check(original.Enabled, "deletion snapshot offers original-target restore");
                Select(valueEdit);
                Check(restore.Enabled && original.Enabled, "value snapshot offers single-value restore or a new-key data copy");
                Select(valueCreate);
                Check(!restore.Enabled && original.Enabled, "newly created value only offers removal at original position");
                Select(incompleteMenu);
                Check(restore.Enabled && !original.Enabled, "creation without a completion receipt only allows a plan data copy");
                Select(createdMenu);
                Check(original.Enabled && original.Text.Contains("撤销新建"), "verified creation record exposes explicit undo action");
                var details = (TextBox)type.GetField("details", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;
                Check(details.Text.Contains("关联文件快照") && details.Text.Contains("不会自动恢复文件")
                    && !File.Exists(RegistryTreeOperations.InspectBackup(createdMenu).RelatedFileBackup), "linked file snapshot is displayed as separate recovery guidance without opening or creating it");
                if(renderDirectory != null)
                {
                    Directory.CreateDirectory(renderDirectory);
                    using var bitmap = new Bitmap(form.Width, form.Height);
                    form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
                    bitmap.Save(Path.Combine(renderDirectory, "registry-history.png"), ImageFormat.Png);
                }
                form.Close();
            }
            bool unchanged = before.All(pair => File.Exists(pair.Key)
                && pair.Value == Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(pair.Key))));
            Check(unchanged, "opening and selecting history never writes snapshots or state");
            string absent = Path.Combine(fixture, "not-created");
            using(var form = (Form)Activator.CreateInstance(type, new object[] { absent })!)
                Check(!Directory.Exists(absent), "empty history does not create a backup directory");
            Console.WriteLine($"Registry history OK: {checks} checks; fixtures only, no registry writes or recovery invoked.");
        }
        finally
        {
            // Only direct files created in this unique owned fixture; no recursive deletion.
            foreach(string file in Directory.GetFiles(fixture)) File.Delete(file);
            Directory.Delete(fixture);
        }
    }
}
