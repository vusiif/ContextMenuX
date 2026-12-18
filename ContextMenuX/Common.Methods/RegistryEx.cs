using Microsoft.Win32;
using System;
using System.Security.AccessControl;

namespace ContextMenuX.Methods
{
    public static class RegistryEx
    {
        public const string CLASSES_ROOT = "HKEY_CLASSES_ROOT";
        public const string CURRENT_USER = "HKEY_CURRENT_USER";
        public const string LOCAL_MACHINE = "HKEY_LOCAL_MACHINE";
        public const string CURRENT_CONFIG = "HKEY_CURRENT_CONFIG";
        public const string USERS = "HKEY_USERS";

        public const string HKCR = "HKCR";
        public const string HKCU = "HKCU";
        public const string HKLM = "HKLM";
        public const string HKCC = "HKCC";
        public const string HKU = "HKU";

        private static RegistryTreeOperations Operations(RegistryView view = RegistryView.Default) =>
            new RegistryTreeOperations(System.IO.Path.Combine(AppConfig.BackupDir, "RegistryOperations"), view);

        public static void CopyTo(this RegistryKey srcKey, RegistryKey dstKey)
        {
            CheckMatchingViews(srcKey, dstKey);
            Operations(srcKey.View).TransferIntoEmptyDestination(srcKey.Name, dstKey.Name, false);
        }

        public static void CopyTo(string srcPath, string dstPath) => Operations().Copy(srcPath, dstPath);

        public static void MoveTo(this RegistryKey srcKey, RegistryKey dstKey)
        {
            CheckMatchingViews(srcKey, dstKey);
            Operations(srcKey.View).TransferIntoEmptyDestination(srcKey.Name, dstKey.Name, true);
        }

        public static void MoveTo(string srcPath, string dstPath) => Operations().Move(srcPath, dstPath);
        internal static (string First, string Second) SwapSubmenus(string first, string second, string firstStamp, string secondStamp) =>
            Operations().SwapSubmenus(first, second, firstStamp, secondStamp);

        private static void CheckMatchingViews(RegistryKey source, RegistryKey destination)
        {
            if(source == null || destination == null) throw new ArgumentNullException("Registry key");
            RegistryView effective = Environment.Is64BitProcess ? RegistryView.Registry64 : RegistryView.Registry32;
            if((source.View == RegistryView.Default ? effective : source.View)
                != (destination.View == RegistryView.Default ? effective : destination.View))
                throw new InvalidOperationException("Source and destination registry views differ.");
        }
        public static RegistryKey CreateSubKey(this RegistryKey key, string subKeyName, bool writable)
        {
            using(key.CreateSubKey(subKeyName))
                return key.OpenSubKey(subKeyName, writable);
        }

        /// <summary>获取指定路径注册表项的上一级路径</summary>
        public static string GetParentPath(string regPath) => regPath.Substring(0, regPath.LastIndexOf('\\'));

        /// <summary>获取指定路径注册表项的项名</summary>
        public static string GetKeyName(string regPath) => regPath.Substring(regPath.LastIndexOf('\\') + 1);

        /// <summary>获取指定路径注册表项的根项项名</summary>
        public static string GetRootName(string regPath) => regPath.Substring(0, regPath.IndexOf('\\'));

        /// <summary>获取不包含根项部分的注册表路径</summary>
        public static string GetPathWithoutRoot(string regPath) => regPath.Substring(regPath.IndexOf('\\') + 1);

        /// <summary>删除指定路径的注册表项的指定名称的键值</summary>
        /// <param name="regPath">注册表项路径</param>
        /// <param name="valueName">要删除的键值名称</param>
        /// <param name="throwOnMissingValue">找不到键值时是否抛出异常</param>
        public static void DeleteValue(string regPath, string valueName, bool throwOnMissingValue = false)
        {
            Operations().DeleteValue(regPath, valueName, throwOnMissingValue);
        }

        public static void SetValue(string regPath, string valueName, object value, RegistryValueKind kind = RegistryValueKind.Unknown) =>
            Operations().SetValue(regPath, valueName, value, kind);

        internal static string ReadRawText(string path, string name)
        {
            using var key = GetRegistryKey(path);
            return key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
        }

        internal static RegistryTreeOperations.ValueEdit BeginValueEdit(string path, string name, bool requireKey = true) =>
            Operations().BeginValueEdit(path, name, requireKey);

        internal static void SaveEdits(params RegistryTreeOperations.ValueChange[] changes) => Operations().SaveEdits(changes);

        public static void CreateShellNew(string extensionPath, string openMode, byte[] data) =>
            Operations().CreateShellNew(extensionPath, openMode, data);

        internal static void SetShellVisibility(string path, bool visible, bool subItem, bool skipLegacy, bool? showDisabled) =>
            Operations().SetShellVisibility(path, visible, subItem, skipLegacy, showDisabled);

        internal static void SetShellNewOrder(string path, string[] original, string[] order) =>
            Operations().SetShellNewOrder(path, original, order);

        internal static void SetShellNewText(string regPath, string original, string text) =>
            Operations().SetShellNewText(regPath, original, text);

        public static string CreateTree(string regPath, RegistryTreeOperations.Tree plan) => Operations().CreateTree(regPath, plan);

        internal static string CreateTree(string regPath, RegistryTreeOperations.Tree plan, Func<string> prepareFiles, Action<string> restorePreparedFiles) =>
            Operations().CreateTree(regPath, plan, prepareFiles, restorePreparedFiles);

        public static void CreateIEMenu(string iePath, string text, string script) => Operations().CreateIEMenu(iePath, text, script);

        internal static void SetExtensionBlocked(string[] paths, string name, bool blocked) =>
            Operations().SetExtensionBlocked(paths[0], paths[1], name, blocked);

        internal static Action PrepareUnblock(string[] paths, string name) =>
            Operations().PrepareUnblock(paths[0], paths[1], name);

        internal static string RegistrationStamp(string path) => Operations().RegistrationStamp(path);

        internal static RegistryTreeOperations.ShellNewConflict CompareShellNew(string path) =>
            Operations().CompareShellNew(path);

        internal static RegistryTreeOperations.ShellNewName InspectShellNewName(string extensionPath, string path) =>
            Operations().InspectShellNewName(extensionPath, path);

        internal static Action PrepareDeletion(string path, string loadedStamp, Guid? handler, bool requireDefault, out string physicalPath) =>
            Operations().PrepareDeletion(path, loadedStamp, handler, requireDefault, out physicalPath);

        internal static void MoveHandler(string source, string destination, Guid guid, bool requireDefault) =>
            Operations().MoveHandler(source, destination, guid, requireDefault);

        internal static void DeleteHandler(string path, Guid guid, bool requireDefault) => Operations().DeleteHandler(path, guid, requireDefault);

        public static bool IsShellExtensionVisible(string path, Guid guid) => Operations().IsShellExtensionVisible(path, guid);
        public static void SetShellExtensionVisible(string path, string name, Guid guid, bool visible) => Operations().SetShellExtensionVisible(path, name, guid, visible);

        /// <summary>递归删除指定注册表项及所有子项</summary>
        /// <param name="regPath">注册表路径</param>
        /// <param name="throwOnMissingKey">找不到注册表项时是否抛出异常；其他失败始终抛出</param>
        public static void DeleteKeyTree(string regPath, bool throwOnMissingKey = false) =>
            Operations().Delete(regPath, throwOnMissingKey);
        /// <summary>获取指定注册表路径的根项RegistryKey和不包含根项部分的注册表路径</summary>
        /// <param name="regPath">注册表路径</param>
        /// <param name="root">成功解析返回一个RegistryKey，否则抛出异常</param>
        /// <param name="subRegPath">不包含根项的注册表路径</param>
        public static void GetRootAndSubRegPath(string regPath, out RegistryKey root, out string subRegPath)
        {
            if(string.IsNullOrWhiteSpace(regPath)) throw new ArgumentException("注册表路径为空。", nameof(regPath));
            string rootPath;
            int index = regPath.IndexOf('\\');
            if(index > 0)
            {
                rootPath = regPath.Substring(0, index).ToUpperInvariant();
                subRegPath = regPath.Substring(index + 1);
            }
            else
            {
                rootPath = regPath.ToUpperInvariant();
                subRegPath = string.Empty;
            }
            switch(rootPath)
            {
                case HKCR:
                case CLASSES_ROOT:
                    root = Registry.ClassesRoot;
                    break;
                case HKCU:
                case CURRENT_USER:
                    root = Registry.CurrentUser;
                    break;
                case HKLM:
                case LOCAL_MACHINE:
                    root = Registry.LocalMachine;
                    break;
                case HKU:
                case USERS:
                    root = Registry.Users;
                    break;
                case HKCC:
                case CURRENT_CONFIG:
                    root = Registry.CurrentConfig;
                    break;
                default:
                    throw new ArgumentException("无法识别注册表根项。", nameof(regPath));
            }
        }

        /// <summary>获取指定注册表项路径的RegistryKey</summary>
        /// <param name="regPath">注册表项路径</param>
        /// <param name="writable">写入访问权限</param>
        /// <param name="create">是否创建新项</param>
        public static RegistryKey GetRegistryKey(string regPath, bool writable = false, bool create = false)
        {
            GetRootAndSubRegPath(regPath, out RegistryKey root, out string keyPath);
            using(root)
            {
                if(create) return root.CreateSubKey(keyPath, writable);
                else return root.OpenSubKey(keyPath, writable);
            }
        }

        public static RegistryKey GetRegistryKey(string regPath, RegistryKeyPermissionCheck check, RegistryRights rights)
        {
            GetRootAndSubRegPath(regPath, out RegistryKey root, out string keyPath);
            using(root) return root.OpenSubKey(keyPath, check, rights);
        }
    }
}
