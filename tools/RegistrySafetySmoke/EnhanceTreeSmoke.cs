using ContextMenuX.Methods;
using Microsoft.Win32;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows.Forms;
using System.Xml;

internal static class EnhanceTreeSmoke
{
    internal static void Run(string root, string output, Action<bool, string> check)
    {
        Assembly assembly = typeof(RegistryTreeOperations).Assembly;
        Type planner = assembly.GetType("ContextMenuX.Methods.EnhanceMenuPlan", true)!;
        Type config = assembly.GetType("ContextMenuX.Methods.AppConfig", true)!;
        FieldInfo programs = config.GetField("ProgramsDir")!;
        string previous = (string)programs.GetValue(null)!;
        string scripts = Path.Combine(output, "enhance-scripts");
        Directory.CreateDirectory(scripts);
        string backups = Path.Combine((string)config.GetField("BackupDir")!.GetValue(null)!, "RegistryOperations");
        var ops = new RegistryTreeOperations(backups);
        object Invoke(MethodInfo method, object? target, params object[] args)
        {
            try { return method.Invoke(target, args)!; }
            catch(TargetInvocationException error) when(error.InnerException != null) { ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
        }
        object Build(string xml) { var document = new XmlDocument(); document.LoadXml(xml); return Invoke(planner.GetMethod("Build", BindingFlags.Static | BindingFlags.NonPublic)!, null, document.DocumentElement!); }
        string Create(object plan, string path) => (string)Invoke(planner.GetMethod("Create", BindingFlags.Instance | BindingFlags.NonPublic)!, plan, path);
        RegistryTreeOperations.Tree Tree(object plan) => (RegistryTreeOperations.Tree)planner.GetProperty("Tree", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(plan)!;
        string Prepare(object plan) => (string)Invoke(planner.GetMethod("WriteScripts", BindingFlags.Instance | BindingFlags.NonPublic)!, plan);
        void Reject<T>(Action action) where T : Exception { try { action(); } catch(T) { return; } throw new InvalidOperationException("Expected " + typeof(T).Name); }
        bool Exists(string path) { using var key = RegistryEx.GetRegistryKey(path); return key != null; }
        string xml = "<Menu><Value><REG_SZ MUIVerb='Planned menu'/><REG_BINARY Bytes='00 ff'/></Value><SubKey>"
            + "<Command><FileName><CreateFile FileName='New.vbs' Content='new script'/><CreateFile FileName='Existing.vbs' Content='replacement'/></FileName><Arguments>/a /b</Arguments></Command>"
            + "<Skipped><Culture>fixture-never</Culture><Value><REG_SZ Test='no'/></Value></Skipped></SubKey></Menu>";
        programs.SetValue(null, scripts);
        try
        {
            string existing = Path.Combine(scripts, "Existing.vbs"), added = Path.Combine(scripts, "New.vbs");
            byte[] original = { 0, 255, 3, 4 }; File.WriteAllBytes(existing, original);
            string path = root + @"\EnhancedTree";
            object plan = Build(xml);
            check(!Exists(path) && !File.Exists(added) && File.ReadAllBytes(existing).SequenceEqual(original), "enhancement planning performs no registry or script writes");
            string record = Create(plan, path);
            check((string?)Registry.GetValue(path, "MUIVerb", null) == "Planned menu" && ((byte[])Registry.GetValue(path, "Bytes", null)!).SequenceEqual(new byte[] { 0, 255 })
                && !Exists(path + @"\Skipped"), "whole enhancement tree retains binary data and conditional filtering");
            check((string?)Registry.GetValue(path + @"\Command", "", null) == CommandTemplate.Compose(added, "/a /b"), "enhancement command quotes the planned script path and preserves arguments");
            var info = RegistryTreeOperations.InspectBackup(record);
            string fileRecord = info.RelatedFileBackup;
            check(!string.IsNullOrEmpty(fileRecord) && FileOperations.Inspect(fileRecord).Before.Length == 2 && FileOperations.Status(fileRecord) == "Completed",
                "checked creation receipt links one bounded two-file snapshot");
            ops.UndoCreation(record);
            check(!Exists(path) && File.Exists(added), "enhancement tree undo removes the menu but preserves scripts pending separate recovery");
            new FileOperations(Path.GetDirectoryName(fileRecord)!).Restore(fileRecord);
            check(!File.Exists(added) && File.ReadAllBytes(existing).SequenceEqual(original), "linked script snapshot restores overwritten bytes and removes a newly created script");

            using(var key = RegistryEx.GetRegistryKey(path, true, true)) key.SetValue("External", "keep");
            Reject<IOException>(() => Create(Build(xml), path));
            check(!File.Exists(added) && File.ReadAllBytes(existing).SequenceEqual(original), "existing enhancement target prevents all script writes");
            string invalid = xml.Replace("</SubKey>", "<Invalid><Value><REG_DWORD Bad='invalid'/></Value></Invalid></SubKey>");
            Reject<FormatException>(() => Build(invalid));
            check(!File.Exists(added) && File.ReadAllBytes(existing).SequenceEqual(original), "invalid later XML value fails during planning before earlier scripts are written");
            Reject<InvalidDataException>(() => Build(xml.Replace("FileName='Existing.vbs'", "FileName='New.vbs'")));
            check(!File.Exists(added), "conflicting planned writes to one script are refused before mutation");
            string noTarget = "<Command><Arguments><CreateFile FileName='Orphan.vbs' Content='unused'/></Arguments></Command>";
            Reject<InvalidDataException>(() => Build(noTarget));
            Reject<InvalidDataException>(() => Build("<Command><FileName>tool.exe</FileName><ShellExecute WindowStyle='11'/></Command>"));
            Reject<InvalidDataException>(() => Build("<Command Default='&quot;&quot; /a'/>"));
            check(!File.Exists(Path.Combine(scripts, "Orphan.vbs")), "Invalid enhancement targets and window styles are refused before preparing files");
            string legacyPath = root + @"\LegacyEnhanceCommand";
            Create(Build("<Command Default='explorer.exe &quot;%v&quot;'/>"), legacyPath);
            check(Registry.GetValue(legacyPath, "", null) is "explorer.exe \"%v\"", "Legacy enhancement commands preserve their original shell arguments");
            string delegatedPath = root + @"\DelegatedEnhanceCommand";
            const string delegateGuid = "{48527bb3-e8de-450b-8910-8c4099cb8624}";
            Create(Build($"<Command><Value><REG_SZ DelegateExecute='{delegateGuid}'/></Value></Command>"), delegatedPath);
            check(Registry.GetValue(delegatedPath, "", null) is "" && Registry.GetValue(delegatedPath, "DelegateExecute", null) is delegateGuid,
                "DelegateExecute-only enhancement commands retain their empty default value");

            var createPrepared = typeof(RegistryTreeOperations).GetMethod("CreateTree", BindingFlags.Instance | BindingFlags.NonPublic, null,
                new[] { typeof(string), typeof(RegistryTreeOperations.Tree), typeof(Func<string>), typeof(Action<string>) }, null)!;
            Action<string> restore = backup => new FileOperations(Path.GetDirectoryName(backup)!).Restore(backup);
            string failPath = root + @"\FailedEnhancement";
            object failedPlan = Build(xml);
            RegistryOperationException failure;
            try { Invoke(createPrepared, new InterruptedTree(backups), failPath, Tree(failedPlan), (Func<string>)(() => Prepare(failedPlan)), restore); throw new InvalidOperationException("Expected tree failure"); }
            catch(RegistryOperationException error) { failure = error; }
            var failed = RegistryTreeOperations.InspectBackup(failure.BackupPath);
            check(Exists(failPath) && File.Exists(added) && failed.State == "Failed" && !RegistryTreeOperations.CanUndoCreation(failure.BackupPath), "registry interruption preserves scripts and partial tree without automatic undo");
            check(failed.Error.Contains(".files.json") && failure.Message.Contains("关联文件快照"), "registry failure records the completed script snapshot for separate review");

            string preflight = root + @"\FilePreparationFailure";
            try { Invoke(createPrepared, ops, preflight, Tree(plan), (Func<string>)(() => throw new IOException("Injected file preparation error")), restore); throw new InvalidOperationException("Expected preparation failure"); }
            catch(RegistryOperationException) { }
            check(!Exists(preflight), "file preparation failure leaves the planned registry target absent");

            var fileOps = new FileOperations(Path.Combine(output, "failed-preparation-backups"));
            string partialScript = Path.Combine(scripts, "Partial.vbs");
            string otherScript = Path.Combine(scripts, "External.vbs");
            File.WriteAllText(otherScript, "old");
            Func<string> partialPreparation = () => fileOps.Execute("Enhance.CreateScripts", new[] { partialScript, otherScript }, () =>
            {
                File.WriteAllText(partialScript, "partial");
                // Simulate an external update before the failed operation records its final state.
                File.WriteAllText(otherScript, "external");
                throw new IOException("Injected partial file preparation failure");
            });
            bool attemptedRestore = false;
            Action<string> detectRestore = backup => { attemptedRestore = true; restore(backup); };
            try
            {
                Invoke(createPrepared, ops, preflight, Tree(plan), partialPreparation, detectRestore);
                throw new InvalidOperationException("Expected partial preparation failure");
            }
            catch(RegistryOperationException error)
            {
                check(RegistryTreeOperations.InspectBackup(error.BackupPath).Error.Contains(".files.json"),
                    "A partially prepared script set retains the failed file snapshot for manual inspection");
            }
            check(!attemptedRestore && !Exists(preflight) && File.ReadAllText(otherScript) == "external",
                "Failed preparation never automatically restores files that may contain unrelated edits");

            string rolledBack = root + @"\UnstartedEnhancement";
            string merelyPrepared = Path.Combine(scripts, "OnlyPrepared.vbs");
            byte[] before = File.ReadAllBytes(existing);
            var rollbackPlan = Build(xml.Replace("New.vbs", "OnlyPrepared.vbs").Replace("Content='replacement'", "Content='temporary replacement'"));
            Reject<RegistryOperationException>(() => Invoke(createPrepared, new RefusedRoot(backups), rolledBack, Tree(rollbackPlan),
                (Func<string>)(() => Prepare(rollbackPlan)), restore));
            check(!Exists(rolledBack) && !File.Exists(merelyPrepared) && File.ReadAllBytes(existing).SequenceEqual(before),
                "a refused registry root restores unchanged prepared files and removes the newly prepared script");

            string externallyChanged = root + @"\UnstartedChangedEnhancement";
            var conflict = new RefusedRoot(backups, () => File.WriteAllText(merelyPrepared, "external edit"));
            Reject<RegistryOperationException>(() => Invoke(createPrepared, conflict, externallyChanged, Tree(rollbackPlan),
                (Func<string>)(() => Prepare(rollbackPlan)), restore));
            check(!Exists(externallyChanged) && File.ReadAllText(merelyPrepared) == "external edit",
                "automatic script recovery preserves a file edited after preparation");

            Type itemType = assembly.GetType("ContextMenuX.Controls.EnhanceShellItem", true)!;
            var itemXml = new XmlDocument(); itemXml.LoadXml("<Menu Default='UI caption'><SubKey><Command Default='tool.exe /a'/></SubKey></Menu>");
            string uiPath = root + @"\EnhanceActualItem";
            using(var control = (Control)Activator.CreateInstance(itemType, true)!)
            {
                itemType.GetProperty("RegPath")!.SetValue(control, uiPath); itemType.GetProperty("ItemXE")!.SetValue(control, itemXml.DocumentElement);
                itemType.GetProperty("ItemVisible")!.SetValue(control, true);
                string uiRecord = Directory.GetFiles(backups, "*.registry.json").Single(file => RegistryTreeOperations.InspectBackup(file).Source == uiPath);
                check(RegistryTreeOperations.InspectBackup(uiRecord).SnapshotKind == "CreatedTree" && (string?)Registry.GetValue(uiPath + @"\Command", "", null) == "tool.exe /a",
                    "actual enhancement checkbox backend creates a complete tree record");
                ops.UndoCreation(uiRecord);
            }
            var bundled = new XmlDocument();
            Type resources = assembly.GetType("ContextMenuX.Properties.Resources", true)!;
            bundled.LoadXml((string)resources.GetProperty("EnhanceMenusDic", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!.GetValue(null)!);
            int planned = 0;
            foreach(XmlNode item in bundled.SelectNodes("Data/Group/Shell/Item")!)
            {
                Invoke(planner.GetMethod("Build", BindingFlags.Static | BindingFlags.NonPublic)!, null, item);
                planned++;
            }
            check(planned > 10, "all bundled enhancement Shell rules parse as bounded plans without writing or executing them");
            var duplicate = Tree(Build("<Menu><SubKey><Command Default='first'><Value><REG_SZ Keep='yes'/></Value></Command><command Default='last'/></SubKey></Menu>"));
            check(duplicate.Children.Count == 1 && duplicate.Children["Command"].Values.Single(value => value.Name == "").Data.GetString() == "last"
                && duplicate.Children["Command"].Values.Single(value => value.Name == "Keep").Data.GetString() == "yes", "repeated command nodes merge in XML order with case-insensitive registry names");
        }
        finally { programs.SetValue(null, previous); }
    }

    sealed class InterruptedTree : RegistryTreeOperations
    {
        internal InterruptedTree(string backups) : base(backups) { }
        protected override void WriteTree(RegistryKey target, Tree tree) { target.SetValue("Partial", "retained"); throw new IOException("Injected enhancement interruption"); }
    }
}

internal sealed class RefusedRoot : RegistryTreeOperations
{
    private readonly Action? beforeFailure;
    internal RefusedRoot(string backups, Action? beforeFailure = null) : base(backups) => this.beforeFailure = beforeFailure;
    protected override RegistryKey CreateNew(string path)
    {
        beforeFailure?.Invoke();
        throw new UnauthorizedAccessException("Injected registry root creation refusal");
    }
}
