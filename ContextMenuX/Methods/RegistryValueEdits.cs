using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;

namespace ContextMenuX.Methods
{
    public partial class RegistryTreeOperations
    {
        // An edit is bound to the physical source, original type and unexpanded data
        // the user saw. A changed row must not redirect a pending save.
        internal sealed record ValueEdit(string Path, string Physical, string Name, bool KeyExisted, Value Before)
        {
            internal object Data => Before == null ? null : Decode(Before);
            internal string Text => Before == null ? null
                : Before.Kind is RegistryValueKind.String or RegistryValueKind.ExpandString ? (string)Data
                : throw new IOException("该注册表值不是字符串，不能用文本编辑器修改。");

            internal ValueChange TextChange(string path, string text, RegistryValueKind defaultKind = RegistryValueKind.String)
            {
                if(!string.Equals(Path, Normalize(path), StringComparison.OrdinalIgnoreCase))
                    throw new IOException("当前项目的位置已变化，请刷新后重试。");
                _ = Text;
                return Change(text, Before?.Kind ?? defaultKind);
            }

            internal ValueChange Change(object data, RegistryValueKind kind)
            {
                if(Before != null && Before.Kind != kind)
                    throw new IOException("注册表值的类型与规则不一致，未修改。");
                return new ValueChange(this, data == null ? null : EncodeValue(Name, data, kind));
            }
        }

        internal readonly record struct ValueChange(ValueEdit Edit, Value After);

        internal ValueEdit BeginValueEdit(string path, string name, bool requireKey)
        {
            path = Normalize(path);
            name = CheckValueName(name);
            string physical = ResolveValuePath(path, name);
            using var key = Open(physical);
            if(key == null && requireKey) throw new IOException("注册表项已不存在，请刷新后重试。");
            return new ValueEdit(path, physical, name, key != null, ReadSingleValue(key, name));
        }

        internal void SaveEdits(params ValueChange[] changes)
        {
            lock(Gate)
            {
                foreach(var (edit, after) in changes)
                {
                    var current = BeginValueEdit(edit.Path, edit.Name, edit.KeyExisted);
                    if(!current.Physical.Equals(edit.Physical, StringComparison.OrdinalIgnoreCase)
                        || current.KeyExisted != edit.KeyExisted || !SameRegistryValue(current.Before, edit.Before))
                        throw new IOException("编辑期间注册表项、类型或数据已变化，请刷新后重试。");
                    if(changes.Length > 1 && edit.KeyExisted && !SameRegistryValue(edit.Before, after))
                    {
                        using var key = Open(edit.Physical, true);
                        if(key == null) throw new IOException("注册表项已不存在，请刷新后重试。");
                        _ = ValueKeySecurity(key);
                    }
                }
                var completed = new Stack<string>();
                var created = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    foreach(var (edit, after) in changes)
                    {
                        if(SameRegistryValue(edit.Before, after)) continue;
                        if(!ResolveValuePath(edit.Path, edit.Name).Equals(edit.Physical, StringComparison.OrdinalIgnoreCase))
                            throw new IOException("编辑期间注册表来源已变化，请刷新后重试。");
                        bool exists = edit.KeyExisted || created.Contains(edit.Physical);
                        string file = ChangeValue(edit.Physical, edit.Name, after, after == null ? "DeleteValue" : "SetValue",
                            throwOnMissing: after == null, checkExpected: exists, expected: edit.Before, requireNewKey: !exists);
                        if(file != null) completed.Push(file);
                        if(!exists) created.Add(edit.Physical);
                    }
                }
                catch(Exception error)
                {
                    var failures = new List<Exception>();
                    foreach(string file in completed)
                    {
                        try { RestoreValue(file); }
                        catch(Exception restoreError) { failures.Add(restoreError); }
                    }
                    if(failures.Count == 0) throw;
                    failures.Insert(0, error);
                    throw new IOException("部分修改无法恢复，请核对操作历史。\r\n" + error.Message + "\r\n"
                        + failures[1].Message, new AggregateException(failures));
                }
            }
        }
    }
}
