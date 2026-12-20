using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ContextMenuX.Methods;

internal static class IniWriteSmoke
{
    public static void Run()
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "ini-smoke-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "original.ini");
            string desktop = Path.Combine(directory, "desktop.ini");
            new IniWriter(desktop).SetValue("LocalizedFileNames", "test", "example");
            Check(File.GetAttributes(desktop).HasFlag(FileAttributes.Hidden | FileAttributes.System),
                "New desktop.ini is published with Hidden and System attributes");
            string link = Path.Combine(directory, "alias");
            bool linked = false;
            try { Directory.CreateSymbolicLink(link, directory); linked = true; }
            catch(Exception error) when(error is IOException or UnauthorizedAccessException)
            { Console.WriteLine("SKIP INI directory link: " + error.Message); }
            if(linked)
            {
                try
                {
                    bool rejected = false;
                    try { new IniWriter(Path.Combine(link, "linked.ini")).SetValue("Test", "Key", "bad"); }
                    catch(IOException) { rejected = true; }
                    Check(rejected && !File.Exists(Path.Combine(directory, "linked.ini")), "INI saves refuse a linked parent");
                }
                finally { Directory.Delete(link); }
            }
            File.WriteAllText(path, "[General]\nName = Before\n\n[GeneralExtra] ; comment\nName=Unrelated  \n", new UTF8Encoding(false));
            var timestamp = new DateTime(2020, 1, 2, 0, 0, 0, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(path, timestamp);
            var attributes = FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System | FileAttributes.Archive;
            File.SetAttributes(path, attributes);
            var writer = new IniWriter(path);
            byte[] before = File.ReadAllBytes(path);

            bool Refuses(Action action)
            {
                try { action(); }
                catch(ArgumentException) { return true; }
                return false;
            }
            Check(Refuses(() => writer.SetValue("New\rLine", "Name", "Value"))
                && Refuses(() => writer.SetValue("General", "Missing\nKey", "Value"))
                && Refuses(() => writer.SetValue("General", "Name", "First\nSecond"))
                && Refuses(() => writer.SetValue("General", "Name", "Zero\0"))
                && File.ReadAllBytes(path).SequenceEqual(before) && File.GetAttributes(path) == attributes,
                "INI validation precedes writes to existing or new entries");
            var desktopType = typeof(IniWriter).Assembly.GetType("ContextMenuX.Methods.DesktopIni", true)!;
            var setName = desktopType.GetMethod("SetLocalizedFileNames")!;
            setName.Invoke(null, new object?[] { null, "Missing path" });
            setName.Invoke(null, new object?[] { "  ", "Missing path" });
            byte[] desktopBefore = File.ReadAllBytes(desktop);
            desktopType.GetMethod("DeleteLocalizedFileNames")!.Invoke(null, new object[] { Path.Combine(directory, "a=b.lnk") });
            Check(File.ReadAllBytes(desktop).SequenceEqual(desktopBefore),
                "Removing a file with an unrepresentable INI key leaves unrelated names intact");
            string escapedPath = Path.Combine(directory, "escaped.ini");
            var escaped = new IniWriter(escapedPath);
            escaped.SetValue("General", "Name", @"First\nSecond");
            Check(escaped.GetValue("General", "Name") == @"First\nSecond",
                "Empty desktop.ini inputs are safe and literal line escape sequences round-trip");

            writer.SetValue("general", "name", "Before");
            writer.DeleteKey("General", "Missing");
            Check(File.ReadAllBytes(path).SequenceEqual(before) && File.GetLastWriteTimeUtc(path) == timestamp,
                "Unchanged values and missing deletes avoid a rewrite");

            using(var blocked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                bool refused = false;
                try { writer.SetValue("General", "Name", "Should not persist"); }
                catch(Exception error) when(error is IOException or UnauthorizedAccessException) { refused = true; }
                Check(refused && File.ReadAllBytes(path).SequenceEqual(before) && File.GetAttributes(path) == attributes,
                    "Replacement blocked by an open file preserves its bytes and attributes");
            }

            writer.SetValue("General", "Name", "修改后");
            string expected = "[General]\nName =修改后\n\n[GeneralExtra] ; comment\nName=Unrelated  \n";
            Check(File.ReadAllBytes(path).SequenceEqual(Encoding.UTF8.GetBytes(expected)),
                "Editing a value keeps BOM-free UTF-8, LF, unrelated sections and whitespace");
            Check(File.GetAttributes(path) == attributes, "A successful replacement preserves file attributes");
            Check(writer.GetValue("GeneralExtra", "Name") == "Unrelated", "Section matching honors the closing bracket and suffix comment");
            writer.SetValue("General", "Name", (object?)null);
            Check(writer.GetValue("General", "Name") == "", "A null object value removes the matching key");

            string bomPath = Path.Combine(directory, "unicode.ini");
            var bigEndian = new UnicodeEncoding(true, true);
            File.WriteAllText(bomPath, "[General]\r\nValue=初始\r\n", bigEndian);
            var reader = new IniReader(bomPath);
            reader.AddValue("General", "Value", "新值");
            reader.SaveFile(bomPath);
            Check(File.ReadAllBytes(bomPath).AsSpan().StartsWith(bigEndian.Preamble)
                && new IniWriter(bomPath).GetValue("General", "Value") == "新值",
                "Saving from IniReader preserves the original big-endian Unicode BOM");

            LanguageDownloadSmoke.Run(directory, Check);

            string broken = Path.Combine(directory, "truncated.ini");
            byte[] truncated = File.ReadAllBytes(bomPath)[..^1];
            File.WriteAllBytes(broken, truncated);
            try
            {
                new IniWriter(broken).SetValue("General", "Other", "value");
                throw new InvalidOperationException("Malformed INI should not be rewritten.");
            }
            catch(InvalidDataException) { }
            Check(File.ReadAllBytes(broken).SequenceEqual(truncated), "Malformed INI stays byte-identical");

            string createdPath = Path.Combine(directory, "concurrent.ini");
            Parallel.For(0, 8, i => new IniWriter(createdPath).SetValue("Fixture", "Key" + i, i));
            Check(File.ReadAllBytes(createdPath).AsSpan().StartsWith(Encoding.Unicode.Preamble)
                && Enumerable.Range(0, 8).All(i => new IniWriter(createdPath).GetValue("Fixture", "Key" + i) == i.ToString()),
                "Concurrent writers retain all independent updates and new files retain their Unicode BOM");
            new IniWriter(createdPath) { DeleteFileWhenEmpty = true }.DeleteSection("Fixture");
            Check(!File.Exists(createdPath), "DeleteFileWhenEmpty removes the last section without rewriting an empty file");
            Check(!Directory.EnumerateFiles(directory, ".contextmenux-*").Any(), "INI operations clean up sibling scratch files");
            Console.WriteLine("INI safety OK: content, attributes, encoding, no-op, concurrent edits and replacement failure.");
        }
        finally
        {
            foreach(string path in Directory.EnumerateFiles(directory))
            {
                File.SetAttributes(path, FileAttributes.Normal);
                File.Delete(path);
            }
            Directory.Delete(directory);
        }
    }

    private static void Check(bool condition, string message)
    {
        if(!condition) throw new InvalidOperationException(message);
    }
}
