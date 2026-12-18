using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using System.Security.AccessControl;
using System.Security.Principal;

namespace ContextMenuX.Methods
{
    internal enum ShellNewSortState { Unlocked, ManagedLock, Unavailable }

    internal static class ShellNewSorting
    {
        private const string LockMarker = "ContextMenuX.ShellNewSortLock";
        private const string MarkerVersion = "1";
        private const RegistryRights SortDenyRights = RegistryRights.SetValue | RegistryRights.CreateSubKey | RegistryRights.Delete;
        private const RegistryRights ReadRights = RegistryRights.QueryValues | RegistryRights.ReadPermissions;
        private const AccessControlSections AccessSection = AccessControlSections.Access;
        private static readonly object Gate = new object();
        private static readonly SecurityIdentifier Everyone = new SecurityIdentifier(WellKnownSidType.WorldSid, null);
        private static readonly RegistryAccessRule LockRule = new RegistryAccessRule(Everyone, SortDenyRights, AccessControlType.Deny);

        internal static ShellNewSortState ReadState(string path)
        {
            lock(Gate)
            {
                try
                {
                    using var key = RegistryEx.GetRegistryKey(path, RegistryKeyPermissionCheck.ReadSubTree, ReadRights);
                    return key == null ? ShellNewSortState.Unlocked : ReadState(key, key.GetAccessControl(AccessSection));
                }
                catch(Exception exception) when(exception is UnauthorizedAccessException || exception is SecurityException)
                {
                    return ShellNewSortState.Unavailable;
                }
            }
        }

        // Classes stores one position per extension, even when both registrations exist.
        // Null entries are fixed rows or the separator, and cannot be crossed.
        internal static int[] ReorderRows(string[] rows, int index, bool up)
        {
            if(index < 0 || index >= rows.Length || rows[index] == null) return null;
            (int Start, int End) Group(int i)
            {
                int start = i, end = i + 1;
                bool Same(string name) => string.Equals(name, rows[i], StringComparison.OrdinalIgnoreCase);
                while(start > 0 && Same(rows[start - 1])) start--;
                while(end < rows.Length && Same(rows[end])) end++;
                if(rows.Count(Same) != end - start)
                    throw new IOException("同一扩展名的注册项位于不同位置，无法安全排序。请先核对启用与禁用项。");
                return (start, end);
            }
            var source = Group(index);
            int adjacent = up ? source.Start - 1 : source.End;
            if(adjacent < 0 || adjacent >= rows.Length || rows[adjacent] == null) return null;
            var target = Group(adjacent);
            var left = up ? target : source;
            var right = up ? source : target;
            return Enumerable.Range(0, left.Start)
                .Concat(Enumerable.Range(right.Start, right.End - right.Start))
                .Concat(Enumerable.Range(left.Start, left.End - left.Start))
                .Concat(Enumerable.Range(right.End, rows.Length - right.End)).ToArray();
        }

        // Registrations that could not be displayed must not disappear on a reorder.
        internal static string[] MergeOrder(string[] cached, string[] displayed)
        {
            if(cached == null) return displayed;
            var visible = displayed.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var result = new List<string>();
            int index = 0;
            foreach(string extension in cached)
            {
                if(index < displayed.Length && visible.Contains(extension)) result.Add(displayed[index++]);
                else result.Add(extension);
            }
            while(index < displayed.Length) result.Add(displayed[index++]);
            return result.ToArray();
        }

        internal static void Save(string path, string[] extensions, bool enableLock, Action<string[]> writeSorting)
        {
            lock(Gate)
            {
                using var key = OpenForAclChange(path);
                RegistrySecurity original = key.GetAccessControl(AccessSection);
                ShellNewSortState state = ReadState(key, original);
                if(state == ShellNewSortState.Unavailable) throw ExternalLock();
                if(state == ShellNewSortState.ManagedLock)
                {
                    WithLockRemoved(key, original, () => writeSorting(extensions), relockOnSuccess: true);
                    return;
                }
                if(!enableLock) throw new IOException("新建菜单已取消排序锁，请刷新后重试。");

                RegistrySecurity locked = CopyAccess(original);
                locked.AddAccessRule(LockRule);
                using var writable = OpenForMarkerWrite(path);
                object marker = writable.GetValue(LockMarker);
                if(marker != null && !Equals(marker, MarkerVersion)) throw ExternalLock();
                bool addedMarker = marker == null;
                if(addedMarker) writable.SetValue(LockMarker, MarkerVersion, RegistryValueKind.String);
                bool orderSaved = false;
                try
                {
                    writeSorting(extensions);
                    orderSaved = true;
                    ApplyIfUnchanged(key, original, locked);
                }
                catch(Exception lockError)
                {
                    try
                    {
                        if(addedMarker && Equals(writable.GetValue(LockMarker), MarkerVersion))
                            writable.DeleteValue(LockMarker, false);
                    }
                    catch(Exception cleanupError)
                    {
                        throw new IOException("排序锁未设置，操作标记清理失败。", new AggregateException(lockError, cleanupError));
                    }
                    if(orderSaved) throw new IOException("顺序已保存，但未能加锁。请核对当前权限和操作历史。\r\n" + lockError.Message, lockError);
                    throw;
                }
            }
        }

        internal static void Unlock(string path)
        {
            lock(Gate)
            {
                using var key = OpenForAclChange(path);
                RegistrySecurity original = key.GetAccessControl(AccessSection);
                ShellNewSortState state = ReadState(key, original);
                if(state == ShellNewSortState.Unavailable) throw ExternalLock();
                if(state == ShellNewSortState.Unlocked) return;

                WithLockRemoved(key, original, () =>
                {
                    using var writable = OpenForMarkerWrite(path);
                    if(!Equals(writable.GetValue(LockMarker), MarkerVersion)) throw ExternalLock();
                    writable.DeleteValue(LockMarker, true);
                }, relockOnSuccess: false);
            }
        }

        private static ShellNewSortState ReadState(RegistryKey key, RegistrySecurity security)
        {
            object marker = key.GetValue(LockMarker, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            var allDenies = security.GetAccessRules(true, true, typeof(SecurityIdentifier)).OfType<RegistryAccessRule>()
                .Where(rule => rule.AccessControlType == AccessControlType.Deny).ToArray();
            if(allDenies.Any(rule => !rule.IdentityReference.Equals(Everyone) && PreventsSorting(rule)))
            {
                using var identity = WindowsIdentity.GetCurrent();
                if(allDenies.Any(rule => PreventsSorting(rule) && !rule.IdentityReference.Equals(Everyone) &&
                    (rule.IdentityReference.Equals(identity.User) || identity.Groups?.Contains(rule.IdentityReference) == true)))
                    return ShellNewSortState.Unavailable;
            }
            var denies = allDenies.Where(rule => rule.IdentityReference.Equals(Everyone)).ToArray();
            int matchingRules = denies.Count(rule => CanMergeWithLock(rule) && rule.RegistryRights == SortDenyRights);
            if(Equals(marker, MarkerVersion) && matchingRules == 1) return ShellNewSortState.ManagedLock;
            if(marker != null && !Equals(marker, MarkerVersion)) return ShellNewSortState.Unavailable;
            if(denies.Any(rule => CanMergeWithLock(rule) || PreventsSorting(rule))) return ShellNewSortState.Unavailable;
            return ShellNewSortState.Unlocked;
        }

        private static bool CanMergeWithLock(RegistryAccessRule rule) =>
            !rule.IsInherited && rule.InheritanceFlags == InheritanceFlags.None && rule.PropagationFlags == PropagationFlags.None;

        private static bool PreventsSorting(RegistryAccessRule rule) =>
            (rule.PropagationFlags & PropagationFlags.InheritOnly) == 0 && (rule.RegistryRights & SortDenyRights) != 0;

        private static void WithLockRemoved(RegistryKey key, RegistrySecurity original, Action action, bool relockOnSuccess)
        {
            RegistrySecurity unlocked = CopyAccess(original);
            unlocked.RemoveAccessRuleSpecific(LockRule);
            ApplyIfUnchanged(key, original, unlocked);
            Exception operationError = null;
            try { action(); }
            catch(Exception exception)
            {
                operationError = exception;
                throw;
            }
            finally
            {
                if(relockOnSuccess || operationError != null)
                {
                    try { ApplyIfUnchanged(key, unlocked, original); }
                    catch(Exception restoreError)
                    {
                        throw new IOException("新建菜单的原排序权限未恢复，请核对当前权限。"
                            + Environment.NewLine + restoreError.Message,
                            operationError == null ? restoreError : new AggregateException(operationError, restoreError));
                    }
                }
            }
        }

        private static void ApplyIfUnchanged(RegistryKey key, RegistrySecurity expected, RegistrySecurity desired)
        {
            string current = key.GetAccessControl(AccessSection).GetSecurityDescriptorSddlForm(AccessSection);
            if(!string.Equals(current, expected.GetSecurityDescriptorSddlForm(AccessSection), StringComparison.Ordinal))
                throw new IOException("新建菜单注册表项的权限已由其他操作修改。");
            // SetAccessControl saves only sections marked as modified.
            key.SetAccessControl(CopyAccess(desired));
        }

        private static RegistrySecurity CopyAccess(RegistrySecurity security)
        {
            var copy = new RegistrySecurity();
            copy.SetSecurityDescriptorBinaryForm(security.GetSecurityDescriptorBinaryForm(), AccessSection);
            return copy;
        }

        private static RegistryKey OpenForAclChange(string path) =>
            RegistryEx.GetRegistryKey(path, RegistryKeyPermissionCheck.ReadWriteSubTree, ReadRights | RegistryRights.ChangePermissions)
                ?? throw new IOException("新建菜单的排序缓存尚不存在。请先在资源管理器打开一次“新建”菜单。");

        private static RegistryKey OpenForMarkerWrite(string path) =>
            RegistryEx.GetRegistryKey(path, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryRights.SetValue | RegistryRights.QueryValues)
                ?? throw new IOException("新建菜单的排序缓存已经移除。");

        private static IOException ExternalLock() => new IOException(
            "新建菜单的排序权限由旧版本或其他程序设置。请核对该注册表项的现有权限。");
    }
}
