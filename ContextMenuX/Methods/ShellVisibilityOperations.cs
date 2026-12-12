using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;

namespace ContextMenuX.Methods
{
    public partial class RegistryTreeOperations
    {
        internal const int HiddenCommandFlag = 0x8;
        internal const int HiddenVelocityId = 0x639bc8;

        internal void SetShellVisibility(string path, bool visible, bool subItem, bool skipLegacy, bool? showDisabled)
        {
            lock(Gate)
            {
                path = Normalize(path);
                string physical = ResolveSource(path);
                using var key = Open(physical) ?? throw new IOException("菜单已不存在，请刷新后重试。");
                var changes = new List<(string Name, Value Before, Value After)>();
                void Plan(string name, Value before, object data)
                {
                    Value after = data == null ? null : EncodeValue(name, data, RegistryValueKind.Unknown);
                    if(!SameRegistryValue(before, after)) changes.Add((name, before, after));
                }
                void Marker(string name, bool enabled)
                {
                    Value before = ReadSingleValue(key, name);
                    if((before != null) == enabled) return;
                    if(before != null && (before.Kind != RegistryValueKind.String || Decode(before) is not ""))
                        throw new IOException(name + " 含有自定义数据，未清除。");
                    Plan(name, before, enabled ? "" : null);
                }

                // Changing the display option only needs to convert an already hidden verb.
                bool supportsVelocity = WinOsVersion.Current >= WinOsVersion.Win10_1703;
                bool disabledOnly = supportsVelocity && (showDisabled ?? (ReadSingleValue(key, "ShowAsDisabledIfHidden") != null));
                if(showDisabled.HasValue) Marker("ShowAsDisabledIfHidden", showDisabled.Value);
                if(!showDisabled.HasValue || (!visible && disabledOnly))
                {
                    if(!visible && subItem && !supportsVelocity)
                        throw new InvalidOperationException(AppString.Message.CannotHideSubItem);
                    if(supportsVelocity)
                    {
                        const string name = "HideBasedOnVelocityId";
                        Value before = ReadSingleValue(key, name);
                        if(before == null || (before.Kind == RegistryValueKind.DWord && (int)Decode(before) == HiddenVelocityId))
                            Plan(name, before, visible ? null : HiddenVelocityId);
                        else if(!visible && (subItem || disabledOnly))
                            throw new IOException("已有其他 HideBasedOnVelocityId，无法安全隐藏此菜单。");
                    }
                    if(!subItem)
                    {
                        bool hide = !visible && !disabledOnly;
                        if(!hide || !skipLegacy) Marker("LegacyDisable", hide);
                        Marker("ProgrammaticAccessOnly", hide);
                        if(!hide && WinOsVersion.Current > WinOsVersion.Vista)
                        {
                            const string name = "CommandFlags";
                            Value before = ReadSingleValue(key, name);
                            if(before != null)
                            {
                                if(before.Kind != RegistryValueKind.DWord)
                                    throw new IOException("CommandFlags 类型不是 DWORD，未修改。");
                                int flags = (int)Decode(before);
                                if((flags & HiddenCommandFlag) != 0)
                                {
                                    int remaining = flags & ~HiddenCommandFlag;
                                    Plan(name, before, remaining == 0 ? null : remaining);
                                }
                            }
                        }
                    }
                }

                var completed = new Stack<string>();
                try
                {
                    foreach(var change in changes)
                    {
                        if(!string.Equals(physical, ResolveSource(path), StringComparison.OrdinalIgnoreCase))
                            throw new IOException("菜单来源已变化，请刷新后重试。");
                        bool remove = change.After == null;
                        string backup = ChangeValue(physical, change.Name, change.After, remove ? "DeleteValue" : "SetValue",
                            throwOnMissing: remove, checkExpected: true, expected: change.Before);
                        if(backup != null) completed.Push(backup);
                    }
                }
                catch(Exception error)
                {
                    // Restore only completed writes still matching their own recorded result.
                    var failures = new List<Exception>();
                    foreach(string backup in completed)
                    {
                        try { RestoreValue(backup); }
                        catch(Exception recovery) { failures.Add(recovery); }
                    }
                    if(failures.Count == 0) throw;
                    failures.Insert(0, error);
                    throw new IOException("菜单状态未能完全恢复，请核对操作历史。\r\n" +
                        error.Message + "\r\n" + failures[1].Message, new AggregateException(failures));
                }
            }
        }
    }
}
