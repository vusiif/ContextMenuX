using Microsoft.Win32;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Text.Json;

namespace ContextMenuX.Methods
{
    public partial class RegistryTreeOperations
    {
        public string SetValue(string path, string name, object data, RegistryValueKind kind = RegistryValueKind.Unknown)
        {
            name = CheckValueName(name);
            return ChangeValue(path, name, EncodeValue(name, data, kind), "SetValue");
        }

        public string DeleteValue(string path, string name, bool throwOnMissing = false) =>
            ChangeValue(path, CheckValueName(name), null, "DeleteValue", throwOnMissing);

        internal void SetShellNewOrder(string path, string[] original, string[] order)
        {
            var expected = original == null ? null : EncodeValue("Classes", original, RegistryValueKind.MultiString);
            ChangeValue(path, "Classes", EncodeValue("Classes", order, RegistryValueKind.MultiString), "SetValue",
                checkExpected: true, expected: expected);
        }

        internal void SetShellNewText(string path, string original, string text)
        {
            var expected = original == null ? null : EncodeValue("Data", original, RegistryValueKind.String);
            ChangeValue(path, "Data", EncodeValue("Data", text, RegistryValueKind.String), "SetValue",
                checkExpected: true, expected: expected);
        }

        internal Action PrepareUnblock(string machinePath, string userPath, string name)
        {
            name = CheckValueName(name);
            Value Read(string path)
            {
                using var key = Open(path);
                return ReadSingleValue(key, name);
            }
            var machine = Read(machinePath);
            var user = Read(userPath);
            if(machine == null && user == null) throw new IOException("禁用记录已不存在。");
            return () => ChangeExtensionBlock(machinePath, userPath, name, false, true, machine, user);
        }

        // Preserve descriptive data on existing blocks. Each changed value keeps its own history.
        public void SetExtensionBlocked(string machinePath, string userPath, string name, bool blocked)
            => ChangeExtensionBlock(machinePath, userPath, name, blocked, false, null, null);

        void ChangeExtensionBlock(string machinePath, string userPath, string name, bool blocked,
            bool verify, Value machine, Value user)
        {
            lock(Gate)
            {
                name = CheckValueName(name);
                string Apply(string path, Value expected)
                {
                    using var key = Open(path);
                    Value before = ReadSingleValue(key, name);
                    if(verify && !SameRegistryValue(before, expected))
                        throw new IOException("禁用记录在确认期间发生变化，请刷新核对。");
                    if(blocked == (before != null)) return null;
                    Value after = blocked ? EncodeValue(name, "", RegistryValueKind.String) : null;
                    return ChangeValue(path, name, after, blocked ? "SetValue" : "DeleteValue",
                        checkExpected: key != null, expected: before, requireNewKey: key == null);
                }

                string first = Apply(machinePath, machine);
                try { Apply(userPath, user); }
                catch(Exception error)
                {
                    if(first != null)
                    {
                        try { RestoreValue(first); }
                        catch(Exception recoveryError)
                        {
                            throw new IOException("扩展禁用状态未能全部恢复，请核对两处注册表值及历史记录。\r\n" +
                                error.Message + "\r\n" + recoveryError.Message, new AggregateException(error, recoveryError));
                        }
                    }
                    if(error is RegistryOperationException failed)
                        throw new RegistryOperationException("用户级禁用值可能已部分写入或删除，请核对该路径及历史记录。\r\n" +
                            userPath + "\r\n" + failed.Message, failed.BackupPath, failed);
                    throw;
                }
            }
        }

        /// <summary>Restores only the recorded value, refusing changes made after the saved operation.</summary>
        public string RestoreValue(string backupFile)
        {
            lock(Gate)
            {
                Backup backup = ReadValueBackup(backupFile);
                Value before = backup.Tree.Values.SingleOrDefault();
                using(var key = Open(backup.Source))
                {
                    Value current = ReadSingleValue(key, backup.ValueName);
                    if(SameRegistryValue(current, before)) return null;
                    if(key == null || !SameRegistryValue(current, backup.AfterValue))
                        throw new IOException("当前值已不符合此操作保存的结果，未覆盖。请先核对后续操作或外部修改。");
                }
                return ChangeValue(backup.Source, backup.ValueName, before, "RestoreValue", false, true, backup.AfterValue);
            }
        }

        /// <summary>Copies a saved original value into a new physical key without overwriting data.</summary>
        public string RestoreValueToNewKey(string backupFile, string destination)
        {
            lock(Gate)
            {
                Backup backup = ReadValueBackup(backupFile);
                Value before = backup.Tree.Values.SingleOrDefault();
                if(before == null) throw new InvalidOperationException("该值修改前不存在，没有原始值可复制到新位置。");
                destination = Normalize(destination);
                if(Parse(destination).Hive == RegistryHive.ClassesRoot)
                    throw new InvalidOperationException("恢复到新位置需要明确的物理路径，不能使用 HKCR。");
                return ChangeValue(destination, backup.ValueName, before, "RestoreValueData", false, false, null, true);
            }
        }

        Backup ReadValueBackup(string file)
        {
            Backup backup = ReadBackup(file);
            if(backup.SnapshotKind != "Value") throw new InvalidOperationException("此文件不是单值快照。");
            if(backup.View != View) throw new InvalidOperationException("备份与当前注册表视图不一致。");
            return backup;
        }

        string ChangeValue(string logicalPath, string name, Value after, string operation,
            bool throwOnMissing = false, bool checkExpected = false, Value expected = null, bool requireNewKey = false)
        {
            lock(Gate)
            {
                logicalPath = Normalize(logicalPath);
                if(after == null && !Exists(logicalPath))
                {
                    if(throwOnMissing) throw new IOException("要删除的注册表项不存在。");
                    return null;
                }
                string physical = ResolveValuePath(logicalPath, name);
                Value before;
                string security;
                bool existed;
                using(var key = Open(physical))
                {
                    existed = key != null;
                    before = ReadSingleValue(key, name);
                    security = ValueKeySecurity(key);
                }
                if(requireNewKey && existed) throw new IOException("恢复目标已存在，未覆盖。");
                if(checkExpected && (!existed || !SameRegistryValue(before, expected)))
                    throw new IOException("当前值或类型已变化，未写入。请刷新核对。");
                if(after == null && before == null && throwOnMissing) throw new IOException("要删除的注册表值不存在。");
                if(SameRegistryValue(before, after)) return null;
                var tree = new Tree { SecurityDescriptor = security };
                if(before != null) tree.Values.Add(before);
                var backup = new Backup { SchemaVersion = 2, SnapshotKind = "Value", ValueName = name,
                    KeyExistedBefore = existed, AfterValue = after, Operation = operation,
                    Source = physical, LogicalSource = logicalPath, View = View, Tree = tree };
                string file = SaveBackup(backup);
                try
                {
                    using(var key = existed ? Open(physical, true) : CreateNew(physical))
                    {
                        if(key == null || !SameRegistryValue(ReadSingleValue(key, name), before)
                            || (existed && ValueKeySecurity(key) != security))
                            throw new IOException("目标值或权限在备份后发生变化，未写入。");
                        WriteSingleValue(key, name, after);
                        key.Flush();
                        if(!SameRegistryValue(ReadSingleValue(key, name), after))
                            throw new IOException("单值写入后的类型或数据校验失败。");
                    }
                    SaveState(file, "Completed", null);
                    return file;
                }
                catch(Exception exception) { throw Failure(file, exception); }
            }
        }

        // A single value has a clear source even when both hives define the key: Windows reads the
        // user value first. Edit the copy in effect; add new values and keys on the user side.
        // Whole-tree operations still require one unambiguous source through ResolveSource.
        string ResolveValuePath(string path, string name)
        {
            if(Parse(path).Hive != RegistryHive.ClassesRoot) return path;
            string ancestor = path;
            string suffix = "";
            while(true)
            {
                var (user, machine) = ClassesSources(Parse(ancestor).SubPath);
                bool hasUser = Exists(user), hasMachine = Exists(machine);
                if(hasUser && hasMachine)
                    return (suffix.Length == 0 && !HasValue(user, name) && HasValue(machine, name) ? machine : user) + suffix;
                if(hasUser || hasMachine) return (hasUser ? user : machine) + suffix;
                int split = ancestor.LastIndexOf('\\');
                if(split <= ancestor.IndexOf('\\'))
                    throw new InvalidOperationException("无法确认新 HKCR 项的物理来源，请使用明确的 HKCU 或 HKLM 路径。");
                suffix = ancestor.Substring(split) + suffix;
                ancestor = ancestor.Substring(0, split);
            }
        }

        bool HasValue(string path, string name)
        {
            using var key = Open(path);
            return key != null && key.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase);
        }

        protected virtual void WriteSingleValue(RegistryKey key, string name, Value value)
        {
            if(value == null) key.DeleteValue(name, false);
            else key.SetValue(name, Decode(value), value.Kind);
        }

        static string ValueKeySecurity(RegistryKey key) => key == null ? null : key.GetAccessControl(
            AccessControlSections.Owner | AccessControlSections.Group | AccessControlSections.Access)
            .GetSecurityDescriptorSddlForm(AccessControlSections.Owner | AccessControlSections.Group | AccessControlSections.Access);

        static Value ReadSingleValue(RegistryKey key, string name)
        {
            if(key == null) return null;
            string actualName = key.GetValueNames().FirstOrDefault(candidate => candidate.Equals(name, StringComparison.OrdinalIgnoreCase));
            if(actualName == null) return null;
            RegistryValueKind kind = key.GetValueKind(actualName);
            if(kind == RegistryValueKind.Unknown) throw new NotSupportedException("此原始注册表值类型无法可靠备份，未修改。");
            object data = key.GetValue(actualName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if(data == null) throw new IOException("注册表值在读取时消失，请刷新后重试。");
            return EncodeValue(actualName, data, kind);
        }

        static string CheckValueName(string name)
        {
            name ??= "";
            if(name.Contains('\0')) throw new ArgumentException("注册表值名称不能包含空字符。");
            return name;
        }

        internal static Value EncodeValue(string name, object data, RegistryValueKind kind)
        {
            if(data == null) throw new ArgumentNullException(nameof(data));
            if(kind == RegistryValueKind.Unknown)
                kind = data is int ? RegistryValueKind.DWord : data is byte[] ? RegistryValueKind.Binary
                    : data is string[] ? RegistryValueKind.MultiString : RegistryValueKind.String;
            object converted = kind switch
            {
                RegistryValueKind.String or RegistryValueKind.ExpandString => data.ToString(),
                RegistryValueKind.DWord => Convert.ToInt32(data, CultureInfo.InvariantCulture),
                RegistryValueKind.QWord => Convert.ToInt64(data, CultureInfo.InvariantCulture),
                RegistryValueKind.Binary or RegistryValueKind.None => data is byte[] bytes ? bytes.ToArray() : throw new ArgumentException("二进制值需要 byte[]。"),
                RegistryValueKind.MultiString => data is string[] strings && strings.All(value => value != null)
                    ? strings.ToArray() : throw new ArgumentException("多字符串值需要不含 null 的 string[]。"),
                _ => throw new NotSupportedException("此注册表值类型尚不支持写入保护。")
            };
            var value = new Value { Name = name, Kind = kind, Data = JsonSerializer.SerializeToElement(converted, converted.GetType()) };
            if(!SameValue(converted, Decode(value))) throw new InvalidDataException("注册表值无法无损编码，未修改。");
            return value;
        }

        static bool SameRegistryValue(Value left, Value right) => left == null || right == null ? left == right
            : left.Name.Equals(right.Name, StringComparison.OrdinalIgnoreCase) && left.Kind == right.Kind && SameValue(Decode(left), Decode(right));

        static void ValidateBackup(Backup backup)
        {
            if(backup == null || backup.Tree == null || (backup.SchemaVersion != 1 && backup.SchemaVersion != 2 && backup.SchemaVersion != 3))
                throw new InvalidDataException("注册表数据备份格式无效。");
            ValidateTree(backup.Tree);
            if(backup.SchemaVersion == 1 && backup.SnapshotKind == "Tree")
            {
                if(backup.View is not (RegistryView.Registry32 or RegistryView.Registry64)
                    || backup.Operation is not ("Copy" or "Move" or "Delete" or "RestoreData" or "CreatedState")
                    || !IsPhysical(backup.Source)
                    || (backup.Operation is "Copy" or "Move" or "RestoreData" && !IsPhysical(backup.Destination)))
                    throw new InvalidDataException("注册表树快照的操作、物理路径或视图无效。");
                return;
            }

            static bool IsPhysical(string path)
            {
                try { return Normalize(path) == path && Parse(path).Hive != RegistryHive.ClassesRoot; }
                catch(Exception error) when(error is ArgumentException or NotSupportedException) { return false; }
            }
            if(backup.SchemaVersion == 3 && backup.SnapshotKind == "CreatedTree" && backup.Operation == "CreateTree"
                && !backup.KeyExistedBefore && (backup.View == RegistryView.Registry32 || backup.View == RegistryView.Registry64)
                && Normalize(backup.Source) == backup.Source && Parse(backup.Source).Hive != RegistryHive.ClassesRoot) return;
            if(backup.SchemaVersion != 2 || backup.SnapshotKind != "Value" || backup.ValueName == null
                || backup.ValueName.Contains('\0') || backup.Tree.Values.Count > 1 || backup.Tree.Children.Count != 0
                || (backup.View != RegistryView.Registry32 && backup.View != RegistryView.Registry64)
                || Normalize(backup.Source) != backup.Source || Parse(backup.Source).Hive == RegistryHive.ClassesRoot)
                throw new InvalidDataException("单值备份格式无效。");
            foreach(Value value in backup.Tree.Values.Concat(backup.AfterValue == null ? Array.Empty<Value>() : new[] { backup.AfterValue }))
            {
                if(!string.Equals(value.Name, backup.ValueName, StringComparison.OrdinalIgnoreCase) || Decode(value) == null)
                    throw new InvalidDataException("备份中的值名称或数据无效。");
            }
        }
    }
}
