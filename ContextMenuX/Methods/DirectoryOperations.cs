using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace ContextMenuX.Methods
{
    public partial class FileOperations
    {
        const int MaxTreeEntries = 1024;
        const long MaxTreeBytes = 64L * 1024 * 1024;

        public string DeleteDirectory(string scope, string root) => ChangeDirectory("Directory.Delete", scope, new[] { root }, before => new[] { MissingDirectory(root) });

        public string SetDirectoryAttributes(string scope, string root, FileAttributes attributes) => ChangeDirectory("Directory.Attributes", scope, new[] { root }, before =>
        {
            if(!before[0].Exists) throw new DirectoryNotFoundException(root);
            var desired = before.Select(f => CopyState(f, f.Path)).ToArray();
            desired.First(f => f.Path.Equals(NormalizeDirectory(root), StringComparison.OrdinalIgnoreCase)).Attributes = attributes | FileAttributes.Directory;
            return desired;
        });

        public string MoveDirectory(string scope, string source, string destination) => ChangeDirectory("Directory.Move", scope, new[] { source, destination }, before =>
        {
            source = NormalizeDirectory(source); destination = NormalizeDirectory(destination);
            if(!before.First(f => f.Path == source).Exists) throw new DirectoryNotFoundException(source);
            if(before.First(f => f.Path == destination).Exists) throw new IOException("目录目标已存在，未覆盖。");
            return before.Where(f => Within(f.Path, source)).Select(f => CopyState(f, MapPath(f.Path, source, destination)))
                .Append(MissingDirectory(source)).ToArray();
        });

        public string ReplaceDirectory(string scope, string root, string template)
        {
            root = NormalizeDirectory(root); template = NormalizeDirectory(template);
            if(template == Path.GetPathRoot(template)) throw new InvalidOperationException("模板不能是驱动器根目录。");
            if(Within(root, template) || Within(template, root)) throw new InvalidOperationException("模板目录与目标不能相同或重叠。");
            FileState[] source = CaptureDirectory(new[] { template });
            if(!source[0].Exists) throw new DirectoryNotFoundException("默认模板目录不存在。");
            return ChangeDirectory("Directory.ReplaceDefault", scope, new[] { root }, before => source.Select(f => CopyState(f, MapPath(f.Path, template, root))).ToArray());
        }

        public string CreateWinXGroup(string scope, string root) => ChangeDirectory("Directory.CreateGroup", scope, new[] { root }, before =>
        {
            if(before[0].Exists) throw new IOException("组目录已存在，未覆盖。");
            DateTime now = DateTime.UtcNow;
            return new[] {
                new FileState { Path = NormalizeDirectory(root), Exists = true, IsDirectory = true, Attributes = FileAttributes.Directory | FileAttributes.ReadOnly, CreatedUtc = now, ModifiedUtc = now },
                new FileState { Path = Path.Combine(Normalize(root), "desktop.ini"), Exists = true, Data = new byte[] { 255, 254 }, Attributes = FileAttributes.Hidden | FileAttributes.System, CreatedUtc = now, ModifiedUtc = now }
            };
        });

        string ChangeDirectory(string operation, string scope, string[] roots, Func<FileState[], FileState[]> plan, FileState[] expected = null)
        {
            lock(Gate)
            {
                scope = NormalizeDirectory(scope);
                // A validated restore compares against the paths as recorded by the older writer.
                roots = expected == null ? roots.Select(NormalizeDirectory).ToArray() : roots;
                ValidateDirectoryRoots(scope, roots);
                if(roots.Any(root => Within(BackupDirectory, root) || Within(root, BackupDirectory))) throw new InvalidOperationException("目录目标与备份目录不能重叠。");
                FileState[] before = CaptureDirectory(roots);
                if(expected != null && !Same(before, expected)) throw new IOException("目录已发生后续变化，未覆盖。");
                FileState[] desired = Ordered(plan(before));
                var snapshot = new Snapshot { SchemaVersion = 2, ScopeRoot = scope, Roots = roots, Operation = operation, Before = before };
                ValidateDirectorySnapshot(snapshot, desired);
                if(Same(before, desired)) return null;
                Snapshot roundTrip = JsonSerializer.Deserialize<Snapshot>(JsonSerializer.SerializeToUtf8Bytes(snapshot, Options));
                if(roundTrip == null || !Same(before, roundTrip.Before) || !snapshot.Roots.SequenceEqual(roundTrip.Roots) || snapshot.ScopeRoot != roundTrip.ScopeRoot || snapshot.Operation != roundTrip.Operation)
                    throw new InvalidDataException("目录快照无法无损编码，未执行操作。");
                CheckSafePath(BackupDirectory);
                Directory.CreateDirectory(BackupDirectory);
                string file = Path.Combine(BackupDirectory, DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffffff") + "-" + Guid.NewGuid().ToString("N") + ".files.json");
                WriteChecked(file, snapshot);
                WriteChecked(file + ".result.json", new Result { State = "Prepared" }, true);
                try
                {
                    if(!Same(before, CaptureDirectory(roots))) throw new IOException("目录在备份后变化，未执行修改。");
                    ApplyDirectoryPlan(before, desired);
                    FileState[] after = CaptureDirectory(roots);
                    if(!Same(desired, after)) throw new IOException("目录操作后的内容或属性时间校验失败。");
                    WriteChecked(file + ".result.json", new Result { State = "Completed", After = after }, true);
                    return file;
                }
                catch(Exception error)
                {
                    // A partial tree may contain foreign files; never label it as safe to remove during automatic recovery.
                    try { WriteChecked(file + ".result.json", new Result { State = "Failed", Error = error.Message }, true); }
                    catch(Exception receiptError) { System.Diagnostics.Trace.WriteLine(receiptError); }
                    throw new FileOperationException("目录操作未完成，已保留原数据快照和现场。请刷新核对，必要时提取副本；不自动覆盖恢复。\r\n" + file + "\r\n" + error.Message, file, error);
                }
            }
        }

        string RestoreDirectorySnapshot(string file, Snapshot snapshot)
        {
            Result result = ReadChecked<Result>(file + ".result.json");
            if(!ValidDirectoryAfter(snapshot, result)) throw new InvalidDataException("目录操作缺少完整成功记录，请提取备份副本核对。");
            FileState[] current = CaptureDirectory(snapshot.Roots);
            if(Same(current, snapshot.Before)) return null;
            if(!Same(current, result.After)) throw new IOException("目录出现新增文件、内容、属性或时间变化，未执行原位恢复。");
            return ChangeDirectory("Restore: " + snapshot.Operation, snapshot.ScopeRoot, snapshot.Roots, before => snapshot.Before, result.After);
        }

        static bool ValidDirectoryAfter(Snapshot snapshot, Result result)
        {
            if(result == null || result.State != "Completed" || result.After == null) return false;
            ValidateDirectorySnapshot(snapshot, result.After);
            return true;
        }

        protected virtual FileState[] CaptureDirectory(string[] roots)
        {
            var entries = new List<FileState>();
            long total = 0;
            void Visit(string path, int depth)
            {
                if(depth > 16 || entries.Count >= MaxTreeEntries) throw new IOException("目录深度或条目数量超限，未继续处理。");
                CheckSafePath(path);
                if(Directory.Exists(path))
                {
                    var info = new DirectoryInfo(path);
                    entries.Add(new FileState { Path = path, Exists = true, IsDirectory = true, Attributes = info.Attributes, CreatedUtc = info.CreationTimeUtc, ModifiedUtc = info.LastWriteTimeUtc });
                    foreach(string child in Directory.GetFileSystemEntries(path).OrderBy(p => p, StringComparer.OrdinalIgnoreCase)) Visit(child, depth + 1);
                }
                else
                {
                    FileState state = Capture(path);
                    total += state.Data?.Length ?? 0;
                    if(total > MaxTreeBytes) throw new IOException("目录数据超过 64 MiB，未继续处理。");
                    entries.Add(state);
                }
            }
            foreach(string root in roots)
            {
                CheckSafePath(root);
                if(File.Exists(root)) throw new IOException("目录根位置被文件占用。");
                if(!Directory.Exists(root)) entries.Add(MissingDirectory(root));
                else Visit(root, 0);
            }
            return Ordered(entries);
        }

        protected virtual void ApplyDirectoryPlan(FileState[] before, FileState[] desired)
        {
            var departing = before.Where(f => f.Exists && f.IsDirectory && desired.Any(d => !d.Exists && d.Path.Equals(f.Path, StringComparison.OrdinalIgnoreCase))).ToArray();
            var arriving = before.Where(f => !f.Exists && desired.Any(d => d.Exists && d.IsDirectory && d.Path.Equals(f.Path, StringComparison.OrdinalIgnoreCase))).ToArray();
            if(departing.Length == 1 && arriving.Length == 1)
            {
                string source = departing[0].Path, destination = arriving[0].Path;
                FileState[] mapped = Ordered(before.Where(f => f.Exists && Within(f.Path, source)).Select(f => CopyState(f, MapPath(f.Path, source, destination))));
                if(Same(mapped, Ordered(desired.Where(f => f.Exists && Within(f.Path, destination)))))
                {
                    if(!Same(before, CaptureDirectory(new[] { source, destination }))) throw new IOException("移动前目录变化，未继续。");
                    CheckSafePath(source); CheckSafePath(destination);
                    Directory.Move(source, destination);
                    return;
                }
            }
            var originals = before.Where(f => f.Exists).ToDictionary(f => f.Path, StringComparer.OrdinalIgnoreCase);
            var wanted = desired.Where(f => f.Exists).ToDictionary(f => f.Path, StringComparer.OrdinalIgnoreCase);
            foreach(FileState old in before.Where(f => f.Exists && (!wanted.TryGetValue(f.Path, out FileState replacement) || f.IsDirectory != replacement.IsDirectory)).OrderByDescending(f => f.Path.Length))
            {
                CheckSafePath(old.Path);
                if(old.IsDirectory)
                {
                    if(!Directory.Exists(old.Path) || (File.GetAttributes(old.Path) & ~FileAttributes.ReadOnly) != (old.Attributes & ~FileAttributes.ReadOnly)) throw new IOException("待删除目录状态变化。");
                    File.SetAttributes(old.Path, old.Attributes & ~FileAttributes.ReadOnly);
                    Directory.Delete(old.Path, false); // Unknown children block deletion; never follow a recursive deletion.
                }
                else
                {
                    if(!Same(new[] { old }, new[] { Capture(old.Path) })) throw new IOException("待删除文件已变化。");
                    File.SetAttributes(old.Path, FileAttributes.Normal);
                    File.Delete(old.Path);
                }
                originals.Remove(old.Path);
            }
            foreach(FileState directory in desired.Where(f => f.Exists && f.IsDirectory).OrderBy(f => f.Path.Length))
            {
                CheckSafePath(directory.Path);
                if(originals.TryGetValue(directory.Path, out FileState original))
                {
                    if(!original.IsDirectory || !Directory.Exists(directory.Path)) throw new IOException("目录类型变化。");
                }
                else if(!CreateDirectoryNative(directory.Path, IntPtr.Zero)) throw new Win32Exception(Marshal.GetLastWin32Error(), "目录创建失败或目标已存在。");
            }
            foreach(FileState state in desired.Where(f => f.Exists && !f.IsDirectory))
            {
                CheckSafePath(state.Path);
                if(originals.TryGetValue(state.Path, out FileState original))
                {
                    if(Same(new[] { original }, new[] { state })) continue;
                    if(original.IsDirectory || !Same(new[] { original }, new[] { Capture(state.Path) })) throw new IOException("待修改文件已变化。");
                    File.SetAttributes(state.Path, FileAttributes.Normal);
                    using(var stream = new FileStream(state.Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    {
                        if(stream.Length != original.Data.Length) throw new IOException("文件长度在写入前变化。");
                        byte[] actual = new byte[original.Data.Length];
                        stream.ReadExactly(actual);
                        if(!actual.SequenceEqual(original.Data)) throw new IOException("文件在写入前变化。");
                        stream.SetLength(0); stream.Position = 0; stream.Write(state.Data); stream.Flush(true);
                    }
                }
                else using(var stream = new FileStream(state.Path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { stream.Write(state.Data); stream.Flush(true); }
                SetMetadata(state);
            }
            foreach(FileState directory in desired.Where(f => f.Exists && f.IsDirectory).OrderByDescending(f => f.Path.Length))
            { CheckSafePath(directory.Path); SetMetadata(directory); }
        }

        static void SetMetadata(FileState state)
        {
            if(state.IsDirectory)
            {
                Directory.SetCreationTimeUtc(state.Path, state.CreatedUtc);
                Directory.SetLastWriteTimeUtc(state.Path, state.ModifiedUtc);
            }
            else
            {
                File.SetCreationTimeUtc(state.Path, state.CreatedUtc);
                File.SetLastWriteTimeUtc(state.Path, state.ModifiedUtc);
            }
            File.SetAttributes(state.Path, state.Attributes);
        }

        static void ValidateDirectoryRoots(string scope, string[] roots)
        {
            if(scope == Path.GetPathRoot(scope) || roots == null || roots.Length == 0 || roots.Length > 2) throw new InvalidDataException("需要非驱动器根的明确目录边界。");
            foreach(string root in roots)
                if(root != Normalize(root) || !Within(root, scope) || root == Path.GetPathRoot(root)) throw new InvalidDataException("目录目标越过声明边界。");
            if(roots.Length == 2 && (Within(roots[0], roots[1]) || Within(roots[1], roots[0]))) throw new InvalidDataException("源目标目录不能重叠。");
        }

        static void ValidateDirectorySnapshot(Snapshot snapshot, FileState[] states)
        {
            if(snapshot.ScopeRoot == null || Normalize(snapshot.ScopeRoot) != snapshot.ScopeRoot) throw new InvalidDataException("目录边界无效。");
            ValidateDirectoryRoots(snapshot.ScopeRoot, snapshot.Roots);
            if(states == null || states.Length == 0 || states.Length > MaxTreeEntries) throw new InvalidDataException("目录条目数量无效。");
            var seen = new Dictionary<string, FileState>(StringComparer.OrdinalIgnoreCase);
            long total = 0;
            foreach(FileState state in states)
            {
                if(state == null || state.Path != Normalize(state.Path) || !snapshot.Roots.Any(root => Within(state.Path, root)) || !seen.TryAdd(state.Path, state)
                    || (state.Attributes & FileAttributes.ReparsePoint) != 0 || (state.Exists && state.IsDirectory != state.Attributes.HasFlag(FileAttributes.Directory))) throw new InvalidDataException("目录快照条目无效。");
                if(!state.Exists && !snapshot.Roots.Contains(state.Path, StringComparer.OrdinalIgnoreCase)) throw new InvalidDataException("不存在的目录标记只能是根项。");
                string root = snapshot.Roots.First(candidate => Within(state.Path, candidate));
                if(!state.Path.Equals(root, StringComparison.OrdinalIgnoreCase) && Path.GetRelativePath(root, state.Path).Split('\\').Length > 16)
                    throw new InvalidDataException("目录快照深度超限。");
                if(state.Exists && !state.IsDirectory && (state.Data == null || state.Data.Length > MaxFileBytes)) throw new InvalidDataException("文件数据超限。");
                total += state.Data?.Length ?? 0;
            }
            if(total > MaxTreeBytes) throw new InvalidDataException("目录数据超限。");
            foreach(string root in snapshot.Roots) if(!seen.TryGetValue(root, out FileState entry) || !entry.IsDirectory) throw new InvalidDataException("缺少目录根项。");
            foreach(FileState state in states.Where(f => !snapshot.Roots.Contains(f.Path, StringComparer.OrdinalIgnoreCase)))
                if(!seen.TryGetValue(Path.GetDirectoryName(state.Path), out FileState parent) || !parent.Exists || !parent.IsDirectory) throw new InvalidDataException("目录父项缺失或无效。");
            if(!states.Select(f => f.Path).SequenceEqual(Ordered(states).Select(f => f.Path))) throw new InvalidDataException("目录条目顺序无效。");
        }

        static string NormalizeDirectory(string path) => Path.TrimEndingDirectorySeparator(Normalize(path));
        static bool Within(string path, string root)
        {
            path = Path.TrimEndingDirectorySeparator(path);
            root = Path.TrimEndingDirectorySeparator(root);
            string prefix = Path.EndsInDirectorySeparator(root) ? root : root + "\\";
            return path.Equals(root, StringComparison.OrdinalIgnoreCase) || path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }
        static string MapPath(string path, string from, string to) => path.Equals(from, StringComparison.OrdinalIgnoreCase) ? to : Path.Combine(to, Path.GetRelativePath(from, path));
        static FileState MissingDirectory(string root) => new FileState { Path = NormalizeDirectory(root), IsDirectory = true };
        static FileState CopyState(FileState state, string path) => new FileState { Path = path, Exists = state.Exists, IsDirectory = state.IsDirectory, Data = state.Data, Attributes = state.Attributes, CreatedUtc = state.CreatedUtc, ModifiedUtc = state.ModifiedUtc };
        static FileState[] Ordered(IEnumerable<FileState> states) => states.OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase).ToArray();

        void ExtractDirectorySnapshot(Snapshot snapshot, string destination)
        {
            destination = Normalize(destination); CheckSafePath(destination);
            if(Directory.Exists(destination) || File.Exists(destination)) throw new IOException("提取目录必须不存在。");
            Directory.CreateDirectory(destination);
            var mapping = new List<object>();
            for(int index = 0; index < snapshot.Roots.Length; index++)
            {
                string root = snapshot.Roots[index];
                string targetRoot = Path.Combine(destination, (index + 1).ToString("D2"));
                foreach(FileState state in snapshot.Before.Where(f => f.Exists && Within(f.Path, root)).OrderBy(f => f.Path.Length))
                {
                    string target = MapPath(state.Path, root, targetRoot);
                    CheckSafePath(target);
                    if(state.IsDirectory) Directory.CreateDirectory(target);
                    else using(var stream = new FileStream(target, FileMode.CreateNew, FileAccess.Write)) { stream.Write(state.Data); stream.Flush(true); }
                    mapping.Add(new { Source = state.Path, Copy = Path.GetRelativePath(destination, target), state.IsDirectory });
                }
            }
            using(var stream = new FileStream(Path.Combine(destination, "SOURCE.json"), FileMode.CreateNew, FileAccess.Write))
            { stream.Write(JsonSerializer.SerializeToUtf8Bytes(mapping, Options)); stream.Flush(true); }
        }

        [DllImport("kernel32.dll", EntryPoint = "CreateDirectoryW", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool CreateDirectoryNative(string path, IntPtr securityAttributes);
    }
}
