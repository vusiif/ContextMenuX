using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace ContextMenuX.Methods
{
    /// <summary>Snapshots bounded file sets and declared directory trees; no filesystem transaction or ACL restoration.</summary>
    public partial class FileOperations
    {
        static readonly object Gate = new object();
        const int MaxFileBytes = 16 * 1024 * 1024;
        static readonly JsonSerializerOptions Options = new JsonSerializerOptions { WriteIndented = true };
        public string BackupDirectory { get; }
        public FileOperations(string backupDirectory) { BackupDirectory = Normalize(backupDirectory); }

        public string Execute(string operation, IEnumerable<string> paths, Action action)
        {
            lock(Gate)
            {
                string[] files = paths.Select(Normalize).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                if(files.Length == 0 || files.Length > 32) throw new ArgumentException("一次文件操作需要 1–32 个明确路径。");
                foreach(string file in files)
                    if(file.Equals(BackupDirectory, StringComparison.OrdinalIgnoreCase) || file.StartsWith(BackupDirectory + "\\", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("操作目标不能位于备份目录内。");
                var snapshot = new Snapshot { Operation = operation, Before = files.Select(Capture).ToArray() };
                Snapshot roundTrip = JsonSerializer.Deserialize<Snapshot>(JsonSerializer.SerializeToUtf8Bytes(snapshot, Options));
                if(roundTrip == null || !Same(snapshot.Before, roundTrip.Before) || snapshot.Operation != roundTrip.Operation)
                    throw new InvalidDataException("文件路径或元数据无法无损写入快照，未执行操作。");
                CheckSafePath(BackupDirectory);
                Directory.CreateDirectory(BackupDirectory);
                string backup = Path.Combine(BackupDirectory, DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffffff") + "-" + Guid.NewGuid().ToString("N") + ".files.json");
                WriteChecked(backup, snapshot);
                WriteChecked(backup + ".result.json", new Result { State = "Prepared" }, true);
                bool actionStarted = false;
                try
                {
                    if(!Same(snapshot.Before, files.Select(Capture).ToArray())) throw new IOException("文件在备份后已变化，未执行操作。");
                    actionStarted = true;
                    action();
                    WriteChecked(backup + ".result.json", new Result { State = "Completed", After = files.Select(Capture).ToArray() }, true);
                    return backup;
                }
                catch(Exception exception)
                {
                    try { WriteChecked(backup + ".result.json", new Result { State = "Failed", Error = exception.Message, After = actionStarted ? files.Select(Capture).ToArray() : null }, true); }
                    catch(Exception receiptError) { System.Diagnostics.Trace.WriteLine(receiptError); }
                    throw new FileOperationException("文件操作未完成，已保留备份与现场，请刷新核对。\r\n备份：" + backup + "\r\n" + exception.Message, backup, exception);
                }
            }
        }

        public string Restore(string backup)
        {
            lock(Gate)
            {
                Snapshot snapshot = ReadSnapshot(backup);
                if(snapshot.SchemaVersion == 2) return RestoreDirectorySnapshot(backup, snapshot);
                Result result = ReadChecked<Result>(backup + ".result.json");
                if(!HasFileResult(snapshot, result))
                    throw new InvalidDataException("缺少可信的操作后文件清单，不能原位恢复；可以提取备份副本。");
                ValidateStates(result.After);
                FileState[] current = snapshot.Before.Select(f => Capture(f.Path)).ToArray();
                if(Same(snapshot.Before, current)) return null;
                if(!Same(result.After, current)) throw new IOException("文件内容、属性或时间已被后续操作改变，未覆盖；可以提取备份副本。");
                return Execute("Restore: " + snapshot.Operation, snapshot.Before.Select(f => f.Path), () =>
                {
                    if(!Same(result.After, snapshot.Before.Select(f => Capture(f.Path)).ToArray())) throw new IOException("恢复前文件又发生变化，未覆盖。");
                    foreach(FileState state in snapshot.Before)
                    {
                        FileState expected = result.After.First(f => f.Path.Equals(state.Path, StringComparison.OrdinalIgnoreCase));
                        if(!Same(new[] { expected }, new[] { Capture(state.Path) })) throw new IOException("恢复过程中有文件被改变，已停止后续覆盖。");
                        RestoreFile(state);
                    }
                    if(!Same(snapshot.Before, snapshot.Before.Select(f => Capture(f.Path)).ToArray())) throw new IOException("文件恢复后的校验失败。");
                });
            }
        }

        public void Extract(string backup, string newDirectory)
        {
            lock(Gate)
            {
                Snapshot snapshot = ReadSnapshot(backup);
                if(snapshot.SchemaVersion == 2) { ExtractDirectorySnapshot(snapshot, newDirectory); return; }
                newDirectory = Normalize(newDirectory);
                CheckSafePath(newDirectory);
                if(File.Exists(newDirectory) || Directory.Exists(newDirectory)) throw new IOException("提取目录必须不存在。");
                Directory.CreateDirectory(newDirectory);
                int index = 0;
                var mapping = new List<object>();
                foreach(FileState state in snapshot.Before.Where(f => f.Exists))
                {
                    // Numbered subdirectories prevent collisions and never use stored absolute paths as destinations.
                    string folder = Path.Combine(newDirectory, (++index).ToString("D2"));
                    CheckSafePath(folder);
                    Directory.CreateDirectory(folder);
                    string target = Path.Combine(folder, Path.GetFileName(state.Path));
                    CheckSafePath(target);
                    using(var stream = new FileStream(target, FileMode.CreateNew, FileAccess.Write))
                    { stream.Write(state.Data); stream.Flush(true); }
                    mapping.Add(new { Source = state.Path, Copy = Path.GetRelativePath(newDirectory, target), state.Attributes, state.CreatedUtc, state.ModifiedUtc });
                }
                using(var stream = new FileStream(Path.Combine(newDirectory, "SOURCE.json"), FileMode.CreateNew, FileAccess.Write))
                { stream.Write(JsonSerializer.SerializeToUtf8Bytes(mapping, Options)); stream.Flush(true); }
            }
        }

        public static Snapshot Inspect(string backup) => ReadSnapshot(backup);
        static bool HasFileResult(Snapshot snapshot, Result result) =>
            result?.State is "Completed" or "Failed" && result.After != null
            && snapshot.Before.Select(f => f.Path).SequenceEqual(result.After.Select(f => f.Path), StringComparer.OrdinalIgnoreCase);

        public static bool CanRestore(string backup)
        {
            try
            {
                Snapshot snapshot = ReadSnapshot(backup);
                Result result = ReadChecked<Result>(backup + ".result.json");
                if(snapshot.SchemaVersion == 2) return ValidDirectoryAfter(snapshot, result);
                if(!HasFileResult(snapshot, result)) return false;
                ValidateStates(result.After);
                return true;
            }
            catch(Exception) { return false; }
        }
        public static string Status(string backup)
        {
            try { return ReadChecked<Result>(backup + ".result.json").State ?? "Unknown"; }
            catch(Exception) { return "Unknown"; }
        }

        protected virtual void RestoreFile(FileState state)
        {
            CheckSafePath(state.Path);
            if(File.Exists(state.Path)) File.SetAttributes(state.Path, FileAttributes.Normal);
            if(!state.Exists) { File.Delete(state.Path); return; }
            if(!Directory.Exists(Path.GetDirectoryName(state.Path))) throw new DirectoryNotFoundException("原目录不存在，请先提取副本核对。");
            using(var stream = new FileStream(state.Path, FileMode.Create, FileAccess.Write, FileShare.None))
            { stream.Write(state.Data); stream.Flush(true); }
            File.SetCreationTimeUtc(state.Path, state.CreatedUtc);
            File.SetLastWriteTimeUtc(state.Path, state.ModifiedUtc);
            File.SetAttributes(state.Path, state.Attributes);
        }

        protected virtual FileState Capture(string path)
        {
            CheckSafePath(path);
            if(Directory.Exists(path)) throw new NotSupportedException("当前文件快照不递归备份目录，请选择具体文件。");
            if(!File.Exists(path)) return new FileState { Path = path };
            var before = new FileInfo(path);
            if(before.Length > MaxFileBytes) throw new IOException("单个文件超过 16 MiB，未执行操作。");
            byte[] bytes;
            using(var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if(stream.Length > MaxFileBytes) throw new IOException("文件大小在读取前变化，未执行操作。");
                using(var memory = new MemoryStream()) { stream.CopyTo(memory); bytes = memory.ToArray(); }
            }
            var after = new FileInfo(path);
            if(before.Length != after.Length || before.LastWriteTimeUtc != after.LastWriteTimeUtc || before.Attributes != after.Attributes)
                throw new IOException("文件在读取时变化，未执行操作。");
            return new FileState { Path = path, Exists = true, Data = bytes, Attributes = after.Attributes,
                CreatedUtc = after.CreationTimeUtc, ModifiedUtc = after.LastWriteTimeUtc };
        }

        static bool Same(FileState[] left, FileState[] right) => left.Length == right.Length && left.Zip(right).All(pair =>
            pair.First.Path.Equals(pair.Second.Path, StringComparison.OrdinalIgnoreCase) && pair.First.Exists == pair.Second.Exists
            && pair.First.IsDirectory == pair.Second.IsDirectory
            && (!pair.First.Exists || ((pair.First.IsDirectory || pair.First.Data.SequenceEqual(pair.Second.Data)) && pair.First.Attributes == pair.Second.Attributes
                && pair.First.CreatedUtc == pair.Second.CreatedUtc && pair.First.ModifiedUtc == pair.Second.ModifiedUtc)));

        static Snapshot ReadSnapshot(string file)
        {
            Snapshot snapshot = ReadChecked<Snapshot>(file);
            if(snapshot == null || snapshot.Before == null) throw new InvalidDataException("文件快照格式无效。");
            if(snapshot.SchemaVersion == 1) ValidateStates(snapshot.Before);
            else if(snapshot.SchemaVersion == 2) ValidateDirectorySnapshot(snapshot, snapshot.Before);
            else throw new InvalidDataException("不支持的文件快照版本。");
            return snapshot;
        }
        static void ValidateStates(FileState[] files)
        {
            if(files.Length == 0 || files.Length > 32 || files.Select(f => f?.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() != files.Length)
                throw new InvalidDataException("文件清单为空、重复或超限。");
            foreach(FileState state in files)
                if(state == null || state.IsDirectory || Normalize(state.Path) != state.Path || (state.Exists && (state.Data == null || state.Data.Length > MaxFileBytes
                    || (state.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0))) throw new InvalidDataException("文件快照条目无效。");
        }
        static void WriteChecked<T>(string file, T value, bool overwrite = false)
        {
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(value, Options);
            string digest = Convert.ToHexString(SHA256.HashData(bytes));
            string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            string sidecar = file + ".sha256";
            string hashTemp = temp + ".sha256";
            void PublishDigest(string text, bool replace)
            {
                using(var stream = new FileStream(hashTemp, FileMode.CreateNew, FileAccess.Write))
                {
                    stream.Write(System.Text.Encoding.ASCII.GetBytes(text));
                    stream.Flush(true);
                }
                if(replace) SnapshotFile.ReplaceState(hashTemp, sidecar);
                else File.Move(hashTemp, sidecar);
            }
            try
            {
                using(var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write)) { stream.Write(bytes); stream.Flush(true); }
                if(overwrite && File.Exists(file))
                {
                    // A crash on either side of the atomic receipt swap must leave a verifiable record.
                    ReadVerified(file, out string previous);
                    PublishDigest(previous + "\n" + digest, true);
                    SnapshotFile.ReplaceState(temp, file);
                    PublishDigest(digest, true);
                }
                else
                {
                    PublishDigest(digest, false);
                    File.Move(temp, file);
                }
                _ = ReadChecked<T>(file);
            }
            finally
            {
                if(File.Exists(temp)) File.Delete(temp);
                if(File.Exists(hashTemp)) File.Delete(hashTemp);
            }
        }
        static T ReadChecked<T>(string file) => JsonSerializer.Deserialize<T>(ReadVerified(file, out _));

        static byte[] ReadVerified(string file, out string digest)
        {
            if(new FileInfo(file).Length > 768L * 1024 * 1024) throw new InvalidDataException("快照文件超过读取上限。");
            string sidecar = file + ".sha256";
            if(new FileInfo(sidecar).Length > 256) throw new InvalidDataException("文件校验记录过长。");
            byte[] bytes = File.ReadAllBytes(file);
            digest = Convert.ToHexString(SHA256.HashData(bytes));
            string[] hashes = File.ReadAllText(sidecar).Trim().Split('\n');
            bool transition = hashes.Length == 2 && file.EndsWith(".files.json.result.json", StringComparison.OrdinalIgnoreCase)
                && hashes.All(hash => hash.Length == 64 && hash.All(Uri.IsHexDigit));
            if((hashes.Length != 1 && !transition) || !hashes.Contains(digest, StringComparer.OrdinalIgnoreCase))
                throw new InvalidDataException("文件快照校验失败。");
            return bytes;
        }
        static string Normalize(string path)
        {
            if(string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal)
                || path.IndexOf(':', 2) >= 0) throw new ArgumentException("需要本地绝对路径，不接受网络、设备路径或备用数据流。");
            string relative = path.Substring(Path.GetPathRoot(path).Length);
            if(relative.Split(new[] { '\\', '/' }).Any(part => part.EndsWith(" ", StringComparison.Ordinal) || part.EndsWith(".", StringComparison.Ordinal)))
                throw new ArgumentException("拒绝含末尾空格或句点的路径段，避免 Windows 路径别名越过边界。");
            return Path.GetFullPath(path);
        }
        internal static void CheckSafePath(string path)
        {
            for(string current = Normalize(path); current != null; current = Path.GetDirectoryName(current))
            {
                try
                {
                    if((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) throw new IOException("拒绝重解析点或链接路径：" + current);
                }
                catch(FileNotFoundException) { }
                catch(DirectoryNotFoundException) { }
            }
        }
        public sealed class Snapshot
        {
            public int SchemaVersion { get; set; } = 1;
            public string Operation { get; set; }
            public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
            public FileState[] Before { get; set; }
            public string ScopeRoot { get; set; }
            public string[] Roots { get; set; }
        }
        public sealed class FileState
        {
            public string Path { get; set; }
            public bool Exists { get; set; }
            public bool IsDirectory { get; set; }
            public byte[] Data { get; set; }
            public FileAttributes Attributes { get; set; }
            public DateTime CreatedUtc { get; set; }
            public DateTime ModifiedUtc { get; set; }
        }
        public sealed class Result
        {
            public string State { get; set; }
            public string Error { get; set; }
            public FileState[] After { get; set; }
        }
    }
    public sealed class FileOperationException : IOException
    {
        public string BackupPath { get; }
        public FileOperationException(string message, string backup, Exception inner) : base(message, inner) { BackupPath = backup; }
    }
    static class GuardedFiles
    {
        public static FileOperations History => new FileOperations(Path.Combine(AppConfig.BackupDir, "FileOperations"));
        public static string Run(string operation, string[] paths, Action action) =>
            History.Execute(operation, paths, action);
    }
}
