using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Text.Json;

namespace ContextMenuX.Methods
{
    /// <summary>Data snapshots and guarded tree operations. This is not an OS registry transaction.</summary>
    public partial class RegistryTreeOperations
    {
        private static readonly object Gate = new object();
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions { WriteIndented = true };
        private const int MaxSnapshotBytes = 64 * 1024 * 1024;
        private const int MaxTreeEntries = 32768;
        private const int MaxStatusBytes = 128 * 1024;
        public string BackupDirectory { get; }
        public RegistryView View { get; }

        public RegistryTreeOperations(string backupDirectory, RegistryView view = RegistryView.Default)
        {
            BackupDirectory = Path.GetFullPath(backupDirectory);
            View = view == RegistryView.Default
                ? (Environment.Is64BitProcess ? RegistryView.Registry64 : RegistryView.Registry32) : view;
            if(View != RegistryView.Registry32 && View != RegistryView.Registry64) throw new ArgumentOutOfRangeException(nameof(view));
        }

        public string Copy(string source, string destination) => Transfer(source, destination, false);
        public string Move(string source, string destination) => Transfer(source, destination, true);
        public string TransferIntoEmptyDestination(string source, string destination, bool move) => Transfer(source, destination, move, true);

        /// <summary>Reads and verifies a snapshot without opening or modifying the registry.</summary>
        public static RegistryBackupInfo InspectBackup(string file)
        {
            Backup backup = ReadBackup(file, out string checksum);
            file = Path.GetFullPath(file);
            string state = "Unknown";
            string error = null;
            try
            {
                using(var document = JsonDocument.Parse(SnapshotFile.ReadBounded(file + ".state.json", MaxStatusBytes)))
                {
                    if(document.RootElement.TryGetProperty("State", out var value))
                    {
                        string candidate = value.GetString();
                        if(new[] { "Prepared", "DestinationVerified", "Completed", "Failed" }.Contains(candidate)) state = candidate;
                    }
                    if(document.RootElement.TryGetProperty("Error", out var issue) && issue.ValueKind == JsonValueKind.String)
                        error = issue.GetString();
                }
            }
            catch(FileNotFoundException) { }
            catch(Exception exception) when(exception is IOException or InvalidDataException or JsonException or InvalidOperationException or UnauthorizedAccessException)
            { error = "状态文件无法读取：" + exception.Message; }
            string relatedFiles = null;
            if(backup.SnapshotKind == "CreatedTree")
            {
                try { relatedFiles = ReadCreationReceipt(file, backup).RelatedFileBackup; }
                catch(Exception) { /* An incomplete creation remains inspectable without a valid completion receipt. */ }
            }
            return new RegistryBackupInfo(file, backup.CreatedUtc, backup.Operation, backup.Source,
                backup.Destination, backup.View, state, error, backup.SnapshotKind, backup.ValueName, backup.Tree.Values.Count > 0,
                relatedFiles, backup.AfterValue != null, checksum);
        }

        internal static void CheckCopyTarget(RegistryBackupInfo info, string destination)
        {
            if(string.Equals(Normalize(destination), Normalize(info.Source), StringComparison.OrdinalIgnoreCase))
                throw new IOException("新位置不能与原位置相同。请核对操作状态后使用原位恢复。");
        }

        private string Transfer(string source, string destination, bool move, bool allowExistingEmpty = false,
            Func<Tree, bool> expectedSource = null, bool requireSamePermissions = false)
        {
            lock(Gate)
            {
                source = Normalize(source);
                destination = Normalize(destination);
                if(move && source.Equals(destination, StringComparison.OrdinalIgnoreCase))
                {
                    using(var same = Open(source))
                        if(same == null) throw new IOException("源注册表项不存在。");
                    return null;
                }
                RejectOverlap(source, destination);
                string physicalSource = ResolveSource(source);
                string physicalDestination = destination;
                if(Parse(destination).Hive == RegistryHive.ClassesRoot)
                {
                    if(Exists(destination))
                    {
                        physicalDestination = ResolveSource(destination);
                        if(move && physicalSource.Equals(physicalDestination, StringComparison.OrdinalIgnoreCase)) return null;
                        if(!allowExistingEmpty) throw new IOException("目标注册表项已存在，未覆盖。");
                    }
                    else physicalDestination = (Parse(physicalSource).Hive == RegistryHive.CurrentUser
                            ? @"HKEY_CURRENT_USER\Software\Classes\" : @"HKEY_LOCAL_MACHINE\Software\Classes\")
                            + Parse(destination).SubPath;
                }
                if(move && physicalSource.Equals(physicalDestination, StringComparison.OrdinalIgnoreCase)) return null;
                RejectOverlap(physicalSource, physicalDestination);
                bool destinationExisted = Exists(physicalDestination);
                if(destinationExisted)
                {
                    if(!allowExistingEmpty) throw new IOException("目标注册表项已存在，未覆盖。");
                    using(var existing = Open(physicalDestination))
                        if(existing.ValueCount != 0 || existing.SubKeyCount != 0) throw new IOException("目标不是空注册表项，未覆盖。");
                }
                Tree tree = Capture(physicalSource);
                if(expectedSource != null && !expectedSource(tree)) throw new IOException("源数据或标识已变化，未移动或复制。");
                Backup backup = new Backup { Operation = move ? "Move" : "Copy", Source = physicalSource,
                    Destination = physicalDestination, LogicalDestination = destination, DestinationExistedEmpty = destinationExisted,
                    LogicalSource = source, View = View, Tree = tree };
                string file = SaveBackup(backup);
                try
                {
                    using(var target = destinationExisted ? Open(physicalDestination, true) : CreateNew(physicalDestination))
                    {
                        if(target == null || target.ValueCount != 0 || target.SubKeyCount != 0) throw new IOException("目标状态已变化，未写入。");
                        WriteTree(target, tree);
                    }
                    Tree copied = Capture(physicalDestination);
                    if(!SameData(tree, copied)) throw new IOException("目标数据校验失败。");
                    if(requireSamePermissions && !SameSnapshot(tree, copied))
                        throw new IOException("目标子菜单权限与来源不同，已保留原项。请核对复制位置：" + physicalDestination);
                    SaveState(file, "DestinationVerified", null);
                    if(move)
                    {
                        if(!SameSnapshot(tree, Capture(physicalSource)))
                            throw new IOException("源数据或权限在备份后发生变化，未继续删除源项。");
                        DeleteCore(physicalSource);
                        if(Exists(physicalSource)) throw new IOException("源项删除后的校验失败。");
                    }
                    SaveState(file, "Completed", null);
                    return file;
                }
                catch(Exception exception)
                {
                    throw Failure(file, exception);
                }
            }
        }

        internal (string First, string Second) SwapSubmenus(string firstPath, string secondPath, string firstStamp, string secondStamp)
        {
            lock(Gate)
            {
                string first = ResolveSource(Normalize(firstPath));
                string second = ResolveSource(Normalize(secondPath));
                string parent = RegistryEx.GetParentPath(first);
                if(!parent.Equals(RegistryEx.GetParentPath(second), StringComparison.OrdinalIgnoreCase))
                    throw new IOException("无法交换不同物理目录的子菜单。");
                RejectOverlap(first, second);
                string temporary = parent + @"\ContextMenuX-" + Guid.NewGuid().ToString("N");
                Tree left = Capture(first), right = Capture(second);
                if(firstStamp != RegistrationStamp(first, left) || secondStamp != RegistrationStamp(second, right))
                    throw new IOException("子菜单在加载后发生变化，请重新打开核对。");
                var completed = new Stack<(string From, string To, Tree Expected)>();
                void MoveChecked(string source, string target, Tree expected)
                {
                    Transfer(source, target, true, false, actual => SameSnapshot(expected, actual), requireSamePermissions: true);
                    Tree moved = Capture(target);
                    if(!SameSnapshot(expected, moved)) throw new IOException("移动后的子菜单已变化。");
                    completed.Push((target, source, moved));
                }
                try
                {
                    MoveChecked(first, temporary, left);
                    Tree staged = completed.Peek().Expected;
                    MoveChecked(second, first, right);
                    MoveChecked(temporary, second, staged);
                    return (RegistrationStamp(second, left), RegistrationStamp(first, right));
                }
                catch(Exception error)
                {
                    try
                    {
                        foreach(var step in completed)
                            Transfer(step.From, step.To, true, false, current => SameSnapshot(step.Expected, current), requireSamePermissions: true);
                    }
                    catch(Exception recovery)
                    {
                        throw new IOException("无法安全回退子菜单，请核对临时位置和操作历史。\r\n" + temporary
                            + "\r\n" + error.Message + "\r\n" + recovery.Message, new AggregateException(error, recovery));
                    }
                    throw new IOException("请核对两项及临时位置：" + temporary + "\r\n" + error.Message, error);
                }
            }
        }

        public string Delete(string path, bool throwOnMissing = false) => DeleteChecked(path, throwOnMissing, null);

        static string RegistrationStamp(string physical, Tree tree) =>
            Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { physical, tree })));

        internal string RegistrationStamp(string path)
        {
            string source = ResolveSource(Normalize(path));
            return RegistrationStamp(source, Capture(source));
        }

        // Bind the confirmation to the exact physical source, data and permissions seen before the prompt.
        internal Action PrepareDeletion(string path, string loadedStamp, Guid? handler, bool requireDefault, out string physicalPath)
        {
            path = Normalize(path);
            string source = physicalPath = ResolveSource(path);
            Tree expected = Capture(source);
            if(loadedStamp != null && loadedStamp != RegistrationStamp(source, expected))
                throw new IOException("菜单自加载后已变化，请刷新并核对后再删除。");
            if(handler.HasValue && !MatchesHandler(expected, RegistryEx.GetKeyName(path), handler.Value, requireDefault))
                throw new IOException("处理程序已变化，请刷新后重试。");
            return () => DeleteChecked(path, true, tree => SameSnapshot(expected, tree), source);
        }

        private string DeleteChecked(string path, bool throwOnMissing, Func<Tree, bool> expectedSource, string expectedPath = null)
        {
            lock(Gate)
            {
                path = Normalize(path);
                if(!Exists(path))
                {
                    if(throwOnMissing) throw new IOException("注册表项不存在。");
                    return null;
                }
                string physical = ResolveSource(path);
                if(expectedPath != null && !physical.Equals(expectedPath, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("注册表项的实际来源已变化，未删除。");
                Tree tree = Capture(physical);
                if(expectedSource != null && !expectedSource(tree))
                    throw new IOException("源数据、标识或权限已变化，请刷新核对，未删除。");
                string file = SaveBackup(new Backup { Operation = "Delete", Source = physical,
                    LogicalSource = path, View = View, Tree = tree });
                try
                {
                    if(!SameSnapshot(tree, Capture(physical))) throw new IOException("源数据或权限已变化，未删除。");
                    DeleteCore(physical);
                    if(Exists(physical)) throw new IOException("删除后的校验失败。");
                    SaveState(file, "Completed", null);
                    return file;
                }
                catch(Exception exception) { throw Failure(file, exception); }
            }
        }

        /// <summary>Restores data to an absent physical path; recorded ACLs are not applied.</summary>
        public string RestoreData(string backupFile, string destination)
        {
            lock(Gate)
            {
                Backup backup = ReadBackup(backupFile);
                if(backup.SnapshotKind != "Tree" && backup.SnapshotKind != "CreatedTree") throw new InvalidOperationException("单值快照请使用单值恢复入口，不能作为整棵树恢复。");
                if(backup.View != View) throw new InvalidOperationException("备份与当前注册表视图不一致。");
                destination = Normalize(destination);
                if(Parse(destination).Hive == RegistryHive.ClassesRoot)
                    throw new InvalidOperationException("恢复需要明确指定 HKCU 或 HKLM 等物理来源，不能使用 HKCR 合并视图。");
                if(Exists(destination)) throw new IOException("恢复目标已存在，未覆盖。");
                string file = SaveBackup(new Backup { Operation = "RestoreData", Source = backup.Source,
                    Destination = destination, View = View, Tree = backup.Tree });
                try
                {
                    using(var target = CreateNew(destination)) WriteTree(target, backup.Tree);
                    if(!SameData(backup.Tree, Capture(destination))) throw new IOException("恢复数据校验失败。");
                    SaveState(file, "Completed", null);
                    return file;
                }
                catch(Exception exception) { throw Failure(file, exception); }
            }
        }

        private RegistryOperationException Failure(string file, Exception exception)
        {
            string stateError = null;
            try { SaveState(file, "Failed", exception.Message); }
            catch(Exception stateException) { stateError = stateException.Message; }
            return new RegistryOperationException("注册表操作未完成。源或目标可能保留部分数据，请勿直接重试覆盖。\r\n数据备份："
                + file + (stateError == null ? "" : "\r\n状态记录失败：" + stateError)
                + "\r\n原因：" + exception.Message, file, exception);
        }

        private string SaveBackup(Backup backup)
        {
            FileOperations.CheckSafePath(BackupDirectory);
            Directory.CreateDirectory(BackupDirectory);
            string file = Path.Combine(BackupDirectory, DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff")
                + "-" + Guid.NewGuid().ToString("N") + ".registry.json");
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(backup, JsonOptions);
            if(bytes.Length > MaxSnapshotBytes) throw new InvalidDataException("注册表快照过大，未执行修改。");
            Backup roundTrip = JsonSerializer.Deserialize<Backup>(bytes);
            if(roundTrip == null || !SameSnapshot(backup.Tree, roundTrip.Tree)
                || backup.Source != roundTrip.Source || backup.Destination != roundTrip.Destination
                || backup.LogicalSource != roundTrip.LogicalSource || backup.LogicalDestination != roundTrip.LogicalDestination)
                throw new InvalidDataException("快照无法无损编码，未执行注册表修改。");
            ValidateBackup(roundTrip);
            if(backup.ValueName != roundTrip.ValueName || !SameRegistryValue(backup.AfterValue, roundTrip.AfterValue))
                throw new InvalidDataException("单值快照无法无损编码，未执行注册表修改。");
            WriteBackupFiles(file, bytes);
            SaveState(file, "Prepared", null);
            return file;
        }

        private static Backup ReadBackup(string file) => ReadBackup(file, out _);

        private static void WriteBackupFiles(string file, byte[] bytes)
        {
            if(bytes.Length > MaxSnapshotBytes) throw new InvalidDataException("注册表快照过大。");
            FileOperations.CheckSafePath(file + ".sha256");
            WriteNewFile(file, bytes);
            if(!bytes.AsSpan().SequenceEqual(SnapshotFile.ReadBounded(file, MaxSnapshotBytes)))
                throw new IOException("备份写入校验失败。");
            WriteNewFile(file + ".sha256", System.Text.Encoding.ASCII.GetBytes(Convert.ToHexString(SHA256.HashData(bytes))));
            _ = ReadBackup(file);
        }

        private static void WriteNewFile(string path, byte[] bytes)
        {
            FileOperations.CheckSafePath(path);
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            stream.Write(bytes);
            stream.Flush(true);
        }

        private static Backup ReadBackup(string file, out string checksum)
        {
            byte[] bytes = SnapshotFile.ReadBounded(file, MaxSnapshotBytes);
            checksum = Convert.ToHexString(SHA256.HashData(bytes));
            if(!string.Equals(SnapshotFile.ReadText(file + ".sha256", 256).Trim(), checksum, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("备份校验值不一致，未执行恢复。");
            Backup backup = JsonSerializer.Deserialize<Backup>(bytes);
            ValidateBackup(backup);
            return backup;
        }

        private static void SaveState(string file, string state, string error)
        {
            string destination = file + ".state.json";
            string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            FileOperations.CheckSafePath(destination);
            FileOperations.CheckSafePath(temp);
            bool ownsTemp = false;
            try
            {
                using(var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
                {
                    ownsTemp = true;
                    if(error?.Length > 16384) error = error.Substring(0, 16384);
                    byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new { State = state, Error = error, UpdatedUtc = DateTime.UtcNow });
                    stream.Write(bytes);
                    stream.Flush(true);
                }
                SnapshotFile.ReplaceState(temp, destination);
                ownsTemp = false;
            }
            finally
            {
                if(ownsTemp)
                {
                    try { FileOperations.CheckSafePath(temp); File.Delete(temp); }
                    catch(Exception cleanup) when(cleanup is IOException or UnauthorizedAccessException)
                    { System.Diagnostics.Trace.WriteLine(cleanup); }
                }
            }
        }

        private Tree Capture(string path)
        {
            using(var key = Open(path))
            {
                if(key == null) throw new IOException("源注册表项不存在：" + path);
                int entries = 0;
                long bytes = 0;
                return CaptureKey(key, 0, ref entries, ref bytes);
            }
        }

        private static Tree CaptureKey(RegistryKey key, int depth, ref int entries, ref long bytes)
        {
            if(depth > 128) throw new InvalidDataException("注册表树过深，未执行修改。");
            if(++entries + (long)key.ValueCount + key.SubKeyCount > MaxTreeEntries)
                throw new InvalidDataException("注册表树条目过多，未执行修改。");
            var tree = new Tree { SecurityDescriptor = key.GetAccessControl(AccessControlSections.Owner
                | AccessControlSections.Group | AccessControlSections.Access).GetSecurityDescriptorSddlForm(
                    AccessControlSections.Owner | AccessControlSections.Group | AccessControlSections.Access) };
            bytes += (long)(tree.SecurityDescriptor.Length + key.Name.Length) * 6;
            CheckCaptureSize(bytes);
            foreach(string name in key.GetValueNames().OrderBy(n => n, StringComparer.Ordinal))
            {
                if(++entries > MaxTreeEntries) throw new InvalidDataException("注册表树条目过多，未执行修改。");
                RegistryValueKind kind = key.GetValueKind(name);
                object data = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if(data == null) throw new IOException("注册表值在读取期间消失。");
                var value = new Value { Name = name, Kind = kind, Data = JsonSerializer.SerializeToElement(data, data.GetType()) };
                bytes += name.Length * 6L + value.Data.GetRawText().Length;
                CheckCaptureSize(bytes);
                if(!SameValue(data, Decode(value))) throw new InvalidDataException("注册表值无法无损编码到快照，未执行修改。");
                tree.Values.Add(value);
            }
            foreach(string name in key.GetSubKeyNames().OrderBy(n => n, StringComparer.Ordinal))
                using(var child = key.OpenSubKey(name))
                {
                    if(child == null) throw new IOException("注册表子项在读取期间消失。");
                    tree.Children.Add(name, CaptureKey(child, depth + 1, ref entries, ref bytes));
                }
            return tree;
        }

        private static void CheckCaptureSize(long bytes)
        {
            if(bytes > MaxSnapshotBytes) throw new InvalidDataException("注册表树数据过大，未执行修改。");
        }

        protected virtual void WriteTree(RegistryKey target, Tree tree)
        {
            foreach(Value value in tree.Values) target.SetValue(value.Name, Decode(value), value.Kind);
            foreach(var child in tree.Children)
                using(var key = target.CreateSubKey(child.Key, true)) WriteTree(key, child.Value);
        }

        protected virtual void DeleteCore(string path)
        {
            var parsed = Parse(path);
            int split = parsed.SubPath.LastIndexOf('\\');
            using(var root = RegistryKey.OpenBaseKey(parsed.Hive, View))
            using(var parent = split < 0 ? null : root.OpenSubKey(parsed.SubPath.Substring(0, split), true))
            {
                if(split >= 0 && parent == null) throw new IOException("注册表父项不存在。");
                (parent ?? root).DeleteSubKeyTree(parsed.SubPath.Substring(split + 1), true);
            }
        }

        private static object Decode(Value value) => value.Kind switch
        {
            RegistryValueKind.String or RegistryValueKind.ExpandString => value.Data.GetString(),
            RegistryValueKind.DWord => value.Data.GetInt32(),
            RegistryValueKind.QWord => value.Data.GetInt64(),
            RegistryValueKind.Binary or RegistryValueKind.None => value.Data.Deserialize<byte[]>(),
            RegistryValueKind.MultiString => value.Data.Deserialize<string[]>(),
            _ => throw new InvalidDataException("不支持的注册表值类型。")
        };

        private static bool SameValue(object left, object right)
        {
            if(left is byte[] bytes && right is byte[] otherBytes) return bytes.SequenceEqual(otherBytes);
            if(left is string[] strings && right is string[] otherStrings) return strings.SequenceEqual(otherStrings, StringComparer.Ordinal);
            return Equals(left, right);
        }

        private static void ValidateTree(Tree tree, int depth = 0)
        {
            if(depth > 128 || tree.Values == null || tree.Children == null) throw new InvalidDataException("备份树无效或过深。");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(Value value in tree.Values)
            {
                if(value == null || value.Name == null || value.Name.Contains('\0') || !names.Add(value.Name) || Decode(value) == null)
                    throw new InvalidDataException("备份值无效或重复。");
            }
            names.Clear();
            foreach(var child in tree.Children)
            {
                if(string.IsNullOrEmpty(child.Key) || child.Key.Contains('\\') || child.Key.Contains('\0') || !names.Add(child.Key) || child.Value == null)
                    throw new InvalidDataException("备份子项无效或重复。");
                ValidateTree(child.Value, depth + 1);
            }
        }

        private static bool SameData(Tree left, Tree right) =>
            left.Values.Count == right.Values.Count && left.Children.Count == right.Children.Count
            && left.Values.Zip(right.Values).All(pair => pair.First.Name == pair.Second.Name
                && pair.First.Kind == pair.Second.Kind
                && JsonSerializer.Serialize(Decode(pair.First)) == JsonSerializer.Serialize(Decode(pair.Second)))
            && left.Children.All(child => right.Children.TryGetValue(child.Key, out Tree other) && SameData(child.Value, other));

        private static bool SameSnapshot(Tree left, Tree right) => SameData(left, right)
            && left.SecurityDescriptor == right.SecurityDescriptor
            && left.Children.All(child => SameSnapshot(child.Value, right.Children[child.Key]));

        private string ResolveSource(string path)
        {
            var parsed = Parse(path);
            if(parsed.Hive != RegistryHive.ClassesRoot) return path;
            var (user, machine) = ClassesSources(parsed.SubPath);
            bool hasUser = Exists(user), hasMachine = Exists(machine);
            if(hasUser && hasMachine) throw new InvalidOperationException("HKCR 同时存在用户和机器注册，未修改；请先明确物理来源。");
            if(!hasUser && !hasMachine) throw new IOException("源注册表项不存在。");
            return hasUser ? user : machine;
        }

        /// <summary>The user and machine locations that Windows merges into one HKCR path.</summary>
        protected virtual (string User, string Machine) ClassesSources(string subPath) =>
            (@"HKEY_CURRENT_USER\Software\Classes\" + subPath, @"HKEY_LOCAL_MACHINE\Software\Classes\" + subPath);

        private bool Exists(string path) { using(var key = Open(path)) return key != null; }
        private RegistryKey Open(string path, bool writable = false)
        {
            var parsed = Parse(path);
            using(var root = RegistryKey.OpenBaseKey(parsed.Hive, View)) return root.OpenSubKey(parsed.SubPath, writable);
        }

        protected virtual RegistryKey CreateNew(string path)
        {
            var parsed = Parse(path);
            using(var root = RegistryKey.OpenBaseKey(parsed.Hive, View))
            {
                int status = RegCreateKeyEx(root.Handle, parsed.SubPath, 0, null, 0,
                    (int)(RegistryRights.ReadKey | RegistryRights.WriteKey) | (View == RegistryView.Registry64 ? 0x100 : 0x200),
                    IntPtr.Zero, out SafeRegistryHandle handle, out int disposition);
                if(status != 0) { handle?.Dispose(); throw new Win32Exception(status); }
                if(disposition != 1) { handle.Dispose(); throw new IOException("目标注册表项已存在，未覆盖。"); }
                return RegistryKey.FromHandle(handle, View);
            }
        }

        [DllImport("advapi32.dll", EntryPoint = "RegCreateKeyExW", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int RegCreateKeyEx(SafeRegistryHandle key, string subKey, int reserved, string keyClass,
            int options, int access, IntPtr securityAttributes, out SafeRegistryHandle result, out int disposition);

        private static string Normalize(string path)
        {
            var parsed = Parse(path);
            if(parsed.Hive == RegistryHive.Users || parsed.Hive == RegistryHive.CurrentConfig)
                throw new NotSupportedException("此类根项的别名和来源尚未验证，当前安全树操作暂不执行 HKU/HKCC 写入。");
            string name = parsed.Hive switch
            {
                RegistryHive.ClassesRoot => "HKEY_CLASSES_ROOT", RegistryHive.CurrentUser => "HKEY_CURRENT_USER",
                RegistryHive.LocalMachine => "HKEY_LOCAL_MACHINE", RegistryHive.Users => "HKEY_USERS",
                RegistryHive.CurrentConfig => "HKEY_CURRENT_CONFIG", _ => throw new ArgumentException("不支持的注册表根项。")
            };
            return name + "\\" + parsed.SubPath;
        }

        private static (RegistryHive Hive, string SubPath) Parse(string path)
        {
            if(string.IsNullOrEmpty(path) || path.Contains('\0')) throw new ArgumentException("注册表路径无效。");
            string[] parts = path.TrimEnd('\\').Split('\\');
            if(parts.Length < 2 || parts.Any(string.IsNullOrEmpty)) throw new ArgumentException("拒绝对注册表根项或无效路径执行操作。");
            RegistryHive hive = parts[0].ToUpperInvariant() switch
            {
                "HKCR" or "HKEY_CLASSES_ROOT" => RegistryHive.ClassesRoot,
                "HKCU" or "HKEY_CURRENT_USER" => RegistryHive.CurrentUser,
                "HKLM" or "HKEY_LOCAL_MACHINE" => RegistryHive.LocalMachine,
                "HKU" or "HKEY_USERS" => RegistryHive.Users,
                "HKCC" or "HKEY_CURRENT_CONFIG" => RegistryHive.CurrentConfig,
                _ => throw new ArgumentException("注册表根项无效。")
            };
            return (hive, string.Join("\\", parts.Skip(1)));
        }

        private static void RejectOverlap(string source, string destination)
        {
            if(source.Equals(destination, StringComparison.OrdinalIgnoreCase)
                || source.StartsWith(destination + "\\", StringComparison.OrdinalIgnoreCase)
                || destination.StartsWith(source + "\\", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("源与目标相同或互为父子项，未执行操作。");
        }

        public sealed class Backup
        {
            public int SchemaVersion { get; set; } = 1;
            public string SnapshotKind { get; set; } = "Tree";
            public string ValueName { get; set; }
            public Value AfterValue { get; set; }
            public bool KeyExistedBefore { get; set; }
            public string Operation { get; set; }
            public string Source { get; set; }
            public string LogicalSource { get; set; }
            public string LogicalDestination { get; set; }
            public string Destination { get; set; }
            public bool DestinationExistedEmpty { get; set; }
            public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
            public RegistryView View { get; set; }
            public Tree Tree { get; set; }
            public string RelatedFileBackup { get; set; }
        }
        public sealed class Tree
        {
            public string SecurityDescriptor { get; set; }
            public List<Value> Values { get; set; } = new List<Value>();
            public Dictionary<string, Tree> Children { get; set; } = new Dictionary<string, Tree>();
        }
        public sealed class Value
        {
            public string Name { get; set; }
            public RegistryValueKind Kind { get; set; }
            public JsonElement Data { get; set; }
        }
    }

    public sealed class RegistryBackupInfo
    {
        public string FilePath { get; }
        public DateTime CreatedUtc { get; }
        public string Operation { get; }
        public string Source { get; }
        public string Destination { get; }
        public RegistryView View { get; }
        public string State { get; }
        public string Error { get; }
        public string SnapshotKind { get; }
        public string ValueName { get; }
        public bool HasOriginalValue { get; }
        public string RelatedFileBackup { get; }
        internal string Checksum { get; }
        internal bool HasAfterValue { get; }
        internal bool CanCopy => SnapshotKind != "Value" || HasOriginalValue;
        internal bool CanRestoreOriginal => SnapshotKind switch
        {
            "CreatedTree" => RegistryTreeOperations.CanUndoCreation(FilePath),
            // A failed edit can still have written a known value. RestoreValue compares it again.
            "Value" => State == "Completed" || (State == "Failed" && HasAfterValue),
            "Tree" => State == "Completed" && (Operation == "Move" || Operation == "Delete"),
            _ => false
        };

        internal RegistryBackupInfo(string file, DateTime createdUtc, string operation, string source,
            string destination, RegistryView view, string state, string error, string snapshotKind, string valueName,
            bool hasOriginalValue, string relatedFileBackup, bool hasAfterValue, string checksum)
        {
            FilePath = file; CreatedUtc = createdUtc; Operation = operation; Source = source;
            Destination = destination; View = view; State = state; Error = error;
            SnapshotKind = snapshotKind; ValueName = valueName; HasOriginalValue = hasOriginalValue;
            RelatedFileBackup = relatedFileBackup;
            HasAfterValue = hasAfterValue;
            Checksum = checksum;
        }
    }

    public sealed class RegistryOperationException : IOException
    {
        public string BackupPath { get; }
        public RegistryOperationException(string message, string backupPath, Exception inner) : base(message, inner) => BackupPath = backupPath;
    }
}
