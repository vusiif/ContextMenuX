using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;

namespace ContextMenuX.Methods
{
    public static class DirectoryEx
    {
        public static Action PrepareConfigMigration(string source, string destination, string launcher, out string archive)
        {
            FileOperations.CheckSafePath(source);
            FileOperations.CheckSafePath(destination);
            FileOperations.CheckSafePath(launcher);
            source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));
            destination = Path.TrimEndingDirectorySeparator(Path.GetFullPath(destination));
            if(!File.Exists(launcher)) throw new FileNotFoundException("找不到重启助手：" + launcher);
            if(Path.GetDirectoryName(source) == null || Path.GetDirectoryName(destination) == null
                || (source + "\\").StartsWith(destination + "\\", StringComparison.OrdinalIgnoreCase)
                || (destination + "\\").StartsWith(source + "\\", StringComparison.OrdinalIgnoreCase))
                throw new IOException("配置目录不能相同、相互包含或使用根目录。");
            CheckLocations(source, destination);

            string id = Guid.NewGuid().ToString("N");
            string saved = archive = source + ".backup-" + id;
            string staging = destination + ".pending-" + id;
            return () =>
            {
                // Run only after the restart helper starts and closing is not cancelled.
                CheckLocations(source, destination);
                RequireAbsent(saved);
                RequireAbsent(staging);
                var original = ReadTree(source);
                try
                {
                    Directory.CreateDirectory(staging);
                    foreach(var entry in original)
                    {
                        string from = Path.Combine(source, entry.Key);
                        string to = Path.Combine(staging, entry.Key);
                        FileOperations.CheckSafePath(from);
                        FileOperations.CheckSafePath(to);
                        if(entry.Value == null) Directory.CreateDirectory(to);
                        else File.Copy(from, to, false);
                    }
                    Verify(staging, original);
                    Verify(source, original);
                    CheckLocations(source, destination);
                    Directory.Move(staging, destination);
                }
                catch(Exception error)
                {
                    throw new IOException($"原目录未迁移：{source}\r\n如有未完成的副本，请核对：{staging}\r\n{error.Message}", error);
                }

                // Publishing first keeps a complete Config at a normal startup location throughout.
                try
                {
                    FileOperations.CheckSafePath(source);
                    Directory.Move(source, saved);
                }
                catch(Exception error)
                {
                    throw new IOException($"新副本已生成，但原目录未能改名。启动时优先使用程序旁的 Config。"
                        + $"\r\n原目录：{source}\r\n新副本：{destination}\r\n{error.Message}", error);
                }
            };
        }

        static void CheckLocations(string source, string destination)
        {
            FileOperations.CheckSafePath(source);
            if(!Directory.Exists(source)) throw new DirectoryNotFoundException("找不到原配置目录：" + source);
            RequireAbsent(destination);
            if(!Directory.Exists(Path.GetDirectoryName(destination)))
                throw new DirectoryNotFoundException("目标的上级目录不存在：" + destination);
        }

        static void RequireAbsent(string path)
        {
            FileOperations.CheckSafePath(path);
            if(Directory.Exists(path) || File.Exists(path))
                throw new IOException("目标已存在，请先核对并移走已有内容。未合并或覆盖：" + path);
        }

        static Dictionary<string, string> ReadTree(string root)
        {
            var entries = new Dictionary<string, string>(StringComparer.Ordinal);
            var pending = new Stack<string>();
            pending.Push(root);
            while(pending.Count > 0)
            {
                string directory = pending.Pop();
                FileOperations.CheckSafePath(directory);
                foreach(string path in Directory.EnumerateFileSystemEntries(directory))
                {
                    FileOperations.CheckSafePath(path);
                    string relative = Path.GetRelativePath(root, path);
                    if((File.GetAttributes(path) & FileAttributes.Directory) != 0)
                    {
                        entries.Add(relative, null);
                        pending.Push(path);
                    }
                    else
                    {
                        using var stream = File.OpenRead(path);
                        entries.Add(relative, Convert.ToHexString(SHA256.HashData(stream)));
                    }
                }
            }
            return entries;
        }

        static void Verify(string root, Dictionary<string, string> expected)
        {
            var actual = ReadTree(root);
            if(actual.Count != expected.Count) throw new IOException("配置目录内容已变化：" + root);
            foreach(var entry in expected)
                if(!actual.TryGetValue(entry.Key, out string hash) || hash != entry.Value)
                    throw new IOException("配置内容校验失败：" + Path.Combine(root, entry.Key));
        }
    }
}
