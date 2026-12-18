using ContextMenuX.Methods;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Xml;

internal static class EnhanceScriptSmoke
{
    internal static void Run(string fixture, Assembly assembly, Action<bool, string> check)
    {
        Type config = assembly.GetType("ContextMenuX.Methods.AppConfig", true)!;
        FieldInfo programs = config.GetField("ProgramsDir")!;
        string originalPrograms = (string)programs.GetValue(null)!;
        string directory = Path.Combine(fixture, "Programs");
        Directory.CreateDirectory(directory);
        string backups = Path.Combine((string)config.GetField("BackupDir")!.GetValue(null)!, "FileOperations");
        var ops = new FileOperations(backups);
        Type planner = assembly.GetType("ContextMenuX.Methods.EnhanceMenuPlan", true)!;
        string Write(string name, string content, string? additional = null)
        {
            var doc = new XmlDocument();
            var parent = doc.CreateElement("FileName");
            var file = doc.CreateElement("CreateFile");
            file.SetAttribute("FileName", name); file.SetAttribute("Content", content);
            parent.AppendChild(file);
            if(additional != null)
            {
                var second = (XmlElement)file.CloneNode(true);
                second.SetAttribute("FileName", additional);
                parent.AppendChild(second);
            }
            var command = doc.CreateElement("Command"); command.AppendChild(parent);
            try
            {
                object plan = planner.GetMethod("Build", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, new object[] { command })!;
                planner.GetMethod("WriteScripts", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(plan, null);
                return (string)planner.GetProperty("FirstScript", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(plan)!;
            }
            catch(TargetInvocationException error) when(error.InnerException != null)
            { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
        }
        string Find(string path) => Directory.GetFiles(backups, "*.files.json").Single(file =>
        { var snapshot = FileOperations.Inspect(file); return snapshot.Operation == "Enhance.CreateScripts" && snapshot.Before.Any(state => state.Path == path); });
        void Reject<T>(Action action) where T : Exception
        { try { action(); } catch(T) { return; } throw new InvalidOperationException("Expected " + typeof(T).Name); }
        programs.SetValue(null, directory);
        try
        {
            string path = Write("中文.vbs", "WScript.Echo \"中文\"");
            check(path == Path.Combine(directory, "中文.vbs") && File.ReadAllText(path, Encoding.Unicode) == "WScript.Echo \"中文\"", "actual enhancement script backend writes Unicode text without executing it");
            byte[] bytes = File.ReadAllBytes(path);
            check(bytes.Take(2).SequenceEqual(Encoding.Unicode.GetPreamble()), "enhancement VBS retains its Unicode BOM");
            ops.Restore(Find(path));
            check(!File.Exists(path), "new enhancement script can be undone from file history");
            string overwrite = Path.Combine(directory, "Existing.vbs");
            byte[] before = { 0, 255, 1, 2 };
            File.WriteAllBytes(overwrite, before);
            DateTime timestamp = File.GetLastWriteTimeUtc(overwrite);
            Write("Existing.vbs", "replacement");
            ops.Restore(Find(overwrite));
            check(File.ReadAllBytes(overwrite).SequenceEqual(before) && File.GetLastWriteTimeUtc(overwrite) == timestamp, "overwritten enhancement script restores exact original bytes and timestamp");
            var ansi = CodePagesEncodingProvider.Instance.GetEncoding(0) ?? Encoding.Default;
            string sample = "echo 中文";
            if(ansi.GetString(ansi.GetBytes(sample)) != sample)
            {
                Reject<InvalidDataException>(() => Write("Unicode.cmd", sample));
                check(!File.Exists(Path.Combine(directory, "Unicode.cmd")), "unrepresentable batch text is refused before writing");
                sample = "echo fixture";
            }
            string batch = Write("Fixture.bat", sample, "Other.cmd");
            check(File.ReadAllBytes(batch).SequenceEqual(ansi.GetBytes(sample))
                && File.ReadAllBytes(Path.Combine(directory, "Other.cmd")).SequenceEqual(ansi.GetBytes(sample)),
                "BAT and CMD use the Windows code page without a BOM");
            string protectedPath = Path.Combine(directory, "Protected.vbs");
            File.WriteAllText(protectedPath, "unchanged");
            foreach(var attribute in new[] { FileAttributes.ReadOnly, FileAttributes.Hidden })
            {
                File.SetAttributes(protectedPath, attribute);
                try
                {
                    Reject<FileOperationException>(() => Write("Existing.vbs", "new", "Protected.vbs"));
                    check(File.ReadAllBytes(overwrite).SequenceEqual(before) && File.ReadAllText(protectedPath) == "unchanged"
                        && !Directory.EnumerateFiles(directory, ".contextmenux-*.tmp").Any(), "protected second script prevents batch overwrite: " + attribute);
                }
                finally { File.SetAttributes(protectedPath, FileAttributes.Normal); }
            }
            string conflict = Write("Conflict.vbs", "app text");
            File.WriteAllText(conflict, "external");
            Reject<IOException>(() => ops.Restore(Find(conflict)));
            check(File.ReadAllText(conflict) == "external", "external script changes prevent automatic overwrite during restore");
            Reject<InvalidDataException>(() => Write("..\\outside.vbs", "bad"));
            Reject<InvalidDataException>(() => Write(Path.Combine(directory, "absolute.vbs"), "bad"));
            Reject<InvalidDataException>(() => Write("alias.vbs.", "bad"));
            Reject<InvalidDataException>(() => Write("alias.vbs ", "bad"));
            check(!File.Exists(Path.Combine(fixture, "outside.vbs")) && !File.Exists(Path.Combine(directory, "absolute.vbs")), "script names cannot escape Programs or use path aliases");
            FieldInfo backupDirectory = config.GetField("BackupDir")!;
            string previousBackups = (string)backupDirectory.GetValue(null)!;
            string blocker = Path.Combine(fixture, "backup-blocker");
            File.WriteAllText(blocker, "fixture");
            backupDirectory.SetValue(null, blocker);
            try
            {
                Reject<IOException>(() => Write("Blocked.vbs", "bad"));
                check(!File.Exists(Path.Combine(directory, "Blocked.vbs")), "enhancement script backup failure prevents file creation");
            }
            finally { backupDirectory.SetValue(null, previousBackups); }
        }
        finally { programs.SetValue(null, originalPrograms); }
    }
}
