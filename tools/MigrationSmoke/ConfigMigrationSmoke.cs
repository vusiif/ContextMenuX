using System;
using System.IO;
using ContextMenuX.Methods;

internal static class ConfigMigrationSmoke
{
    internal static void Run()
    {
        string root = Path.Combine(AppContext.BaseDirectory, "config-migration-results", Guid.NewGuid().ToString("N"));
        string source = Path.Combine(root, "portable", "Config");
        string target = Path.Combine(root, "profile", "Config");
        string launcher = Path.Combine(root, "helper.exe");
        Directory.CreateDirectory(Path.Combine(source, "Backup", "Empty"));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        string ini = Path.Combine(source, "Config.ini");
        string backup = Path.Combine(source, "Backup", "历史.bin");
        File.WriteAllText(ini, "original");
        File.WriteAllBytes(backup, new byte[] { 0, 123, 255 });
        int count = 0;
        void Check(bool success, string message)
        {
            if(!success) throw new InvalidOperationException(message);
            Console.WriteLine("PASS config migration: " + message);
            count++;
        }
        void Reject(Action operation, string message)
        {
            try { operation(); }
            catch(IOException) { Check(File.ReadAllText(ini) == "original" && File.Exists(backup), message); return; }
            throw new InvalidOperationException("Expected refusal: " + message);
        }

        Reject(() => DirectoryEx.PrepareConfigMigration(source, target, launcher, out _), "missing restart helper");
        File.WriteAllText(launcher, "fixture only");
        Reject(() => DirectoryEx.PrepareConfigMigration(source, source, launcher, out _), "same directory");
        Reject(() => DirectoryEx.PrepareConfigMigration(source, Path.Combine(source, "Nested"), launcher, out _), "nested target");
        Reject(() => DirectoryEx.PrepareConfigMigration(source, root, launcher, out _), "ancestor target");
        Action pending = DirectoryEx.PrepareConfigMigration(source, target, launcher, out string saved);
        Check(!Directory.Exists(target) && !Directory.Exists(saved), "preflight alone changes nothing");
        Directory.CreateDirectory(target);
        string conflict = Path.Combine(target, "Config.ini");
        File.WriteAllText(conflict, "other");
        Reject(pending, "destination appeared after confirmation");
        Reject(() => DirectoryEx.PrepareConfigMigration(source, target, launcher, out _), "existing destination");
        Check(File.ReadAllText(conflict) == "other", "existing target untouched");

        target = Path.Combine(root, "profile2", "Config");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        pending = DirectoryEx.PrepareConfigMigration(source, target, launcher, out saved);
        using(File.Open(backup, FileMode.Open, FileAccess.Read, FileShare.None))
            Reject(pending, "locked source file");
        Check(!Directory.Exists(target) && !Directory.Exists(saved), "no publication on read failure");

        string link = Path.Combine(source, "linked");
        bool linked = false;
        try { Directory.CreateSymbolicLink(link, Path.GetDirectoryName(conflict)!); linked = true; }
        catch(Exception error) when(error is UnauthorizedAccessException || error is IOException)
        {
            Console.WriteLine("SKIP config migration symbolic link: " + error.Message);
        }
        if(linked)
        {
            try { Reject(pending, "source directory link"); }
            finally { Directory.Delete(link); }
        }

        File.WriteAllText(ini, "saved on close");
        pending();
        Check(!Directory.Exists(source) && Directory.Exists(saved), "original retained under independent name");
        Check(File.ReadAllText(Path.Combine(target, "Config.ini")) == "saved on close"
            && File.ReadAllText(Path.Combine(saved, "Config.ini")) == "saved on close", "closing writes included");
        Check(File.ReadAllBytes(Path.Combine(target, "Backup", "历史.bin")).AsSpan().SequenceEqual(new byte[] { 0, 123, 255 })
            && Directory.Exists(Path.Combine(target, "Backup", "Empty")), "binary backup and empty directory preserved");
        File.WriteAllText(Path.Combine(target, "Config.ini"), "second");
        DirectoryEx.PrepareConfigMigration(target, source, launcher, out string otherArchive)();
        Check(File.ReadAllText(ini) == "second" && !Directory.Exists(target) && Directory.Exists(otherArchive)
            && File.ReadAllText(Path.Combine(saved, "Config.ini")) == "saved on close", "reverse migration keeps both archives");
        Console.WriteLine($"Config migration checks passed: {count}");
    }
}
