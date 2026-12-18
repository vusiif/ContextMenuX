using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ContextMenuX.Methods
{
    public partial class RegistryTreeOperations
    {
        public bool IsShellExtensionVisible(string path, Guid guid)
        {
            lock(Gate) return FindHandlers(Normalize(path) + @"\ContextMenuHandlers", guid).Count != 0;
        }

        /// <summary>Preserves existing registrations through guarded moves; a new handler uses a creation receipt.</summary>
        public string[] SetShellExtensionVisible(string path, string keyName, Guid guid, bool visible)
        {
            lock(Gate)
            {
                path = Normalize(path);
                if(guid == Guid.Empty) throw new ArgumentException("处理程序 GUID 不能为空。");
                if(string.IsNullOrWhiteSpace(keyName) || keyName.Contains('\\') || keyName.Contains('\0'))
                    throw new ArgumentException("处理程序名称必须是单个非空注册表项名。");
                string enabled = path + @"\ContextMenuHandlers", disabled = path + @"\-ContextMenuHandlers";
                var active = FindHandlers(enabled, guid);
                var records = new List<string>();
                if(visible && active.Count != 0) return records.ToArray();
                if(!visible && active.Count == 0) return records.ToArray();
                // Complete enumeration before the first write; access errors must not imply absence.
                var inactive = FindHandlers(disabled, guid);
                try
                {
                    if(visible)
                    {
                        if(inactive.Count > 1) throw new IOException("存在多个同 GUID 的禁用注册，请先在 ShellEx 列表核对，未自动选择。");
                        if(inactive.Count == 1) records.Add(MoveHandler(inactive[0], NewHandlerPath(enabled, RegistryEx.GetKeyName(inactive[0])), guid));
                        else
                        {
                            var tree = new Tree();
                            tree.Values.Add(EncodeValue("", guid.ToString("B"), RegistryValueKind.String));
                            records.Add(CreateTree(NewHandlerPath(enabled, keyName), tree));
                        }
                    }
                    else
                        foreach(string source in active)
                            records.Add(MoveHandler(source, NewHandlerPath(disabled, RegistryEx.GetKeyName(source)), guid));
                    if(IsShellExtensionVisible(path, guid) != visible) throw new IOException("处理程序状态在操作期间发生变化，请核对现场和历史。");
                    return records.ToArray();
                }
                catch(Exception error) when(records.Count != 0)
                {
                    throw new IOException("处理程序操作未全部完成，已完成的移动/创建有独立历史，请刷新核对。\r\n"
                        + string.Join("\r\n", records) + "\r\n" + error.Message, error);
                }
            }
        }

        internal string DeleteHandler(string path, Guid guid, bool requireDefault = false) =>
            DeleteChecked(path, true, tree => MatchesHandler(tree, RegistryEx.GetKeyName(path), guid, requireDefault));

        internal string MoveHandler(string source, string destination, Guid guid, bool requireDefault = false) =>
            Transfer(source, destination, true, false, tree => MatchesHandler(tree, RegistryEx.GetKeyName(source), guid, requireDefault));

        static bool MatchesHandler(Tree tree, string name, Guid expected, bool requireDefault)
        {
            Value value = tree.Values.FirstOrDefault(item => item.Name == "");
            string text = value == null ? null : Decode(value)?.ToString();
            if(value?.Kind == RegistryValueKind.ExpandString) text = Environment.ExpandEnvironmentVariables(text);
            if(!GuidEx.TryParse(text, out Guid guid) && !requireDefault) GuidEx.TryParse(name, out guid);
            return guid != Guid.Empty && guid == expected;
        }

        List<string> FindHandlers(string parent, Guid guid)
        {
            var matches = new List<string>();
            using(var key = Open(parent))
            {
                if(key == null) return matches;
                string[] names = key.GetSubKeyNames();
                if(names.Length > 1024) throw new IOException("处理程序目录超过 1024 项，当前操作未继续。");
                foreach(string name in names)
                {
                    using(var child = key.OpenSubKey(name))
                    {
                        if(child == null) throw new IOException("处理程序在枚举期间变化，请刷新后重试。");
                        if(!GuidEx.TryParse(child.GetValue("")?.ToString(), out Guid candidate)) GuidEx.TryParse(name, out candidate);
                        if(candidate != Guid.Empty && candidate == guid) matches.Add(parent + "\\" + name);
                    }
                }
            }
            return matches;
        }

        string NewHandlerPath(string parent, string name)
        {
            for(int index = 0; index <= 1024; index++)
            {
                string path = parent + "\\" + name + (index == 0 ? "" : " (" + index + ")");
                if(!Exists(path)) return path;
            }
            throw new IOException("无法选择不存在的处理程序目标，未覆盖。");
        }
    }
}
