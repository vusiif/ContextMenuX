using Microsoft.Win32;
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace ContextMenuX.Methods
{
    public partial class RegistryTreeOperations
    {
        public static Tree CreateMenuPlan(string text, string command, bool submenu)
        {
            if(string.IsNullOrWhiteSpace(text)) throw new ArgumentException("菜单名称不能为空。");
            var tree = new Tree();
            tree.Values.Add(EncodeValue("MUIVerb", text, RegistryValueKind.String));
            if(submenu) tree.Values.Add(EncodeValue("SubCommands", "", RegistryValueKind.String));
            else
            {
                if(string.IsNullOrWhiteSpace(command)) throw new ArgumentException("菜单命令不能为空。");
                var child = new Tree();
                child.Values.Add(EncodeValue("", command, RegistryValueKind.String));
                tree.Children.Add("command", child);
            }
            return tree;
        }

        public string CreateIEMenu(string iePath, string text, string script)
        {
            lock(Gate)
            {
                if(string.IsNullOrWhiteSpace(text) || text.Contains('\\') || text.Contains('\0'))
                    throw new ArgumentException("菜单名称必须是非空的单个注册表项名，不能包含反斜杠或 NUL。");
                if(string.IsNullOrWhiteSpace(script)) throw new ArgumentException("脚本路径或 URL 不能为空。");
                iePath = Normalize(iePath);
                if(Exists(iePath + @"\-MenuExt\" + text)) throw new IOException("同名菜单已禁用，未重复创建。请先刷新核对。");
                var plan = new Tree();
                plan.Values.Add(EncodeValue("", script, RegistryValueKind.String));
                return CreateTree(iePath + @"\MenuExt\" + text, plan);
            }
        }

        public static Tree CreateOpenWithPlan(string text, string command)
        {
            if(string.IsNullOrWhiteSpace(text) || string.IsNullOrWhiteSpace(command))
                throw new ArgumentException("应用名称和命令不能为空。");
            var tree = new Tree();
            tree.Values.Add(EncodeValue("FriendlyAppName", text, RegistryValueKind.String));
            var commandTree = new Tree();
            commandTree.Values.Add(EncodeValue("", command, RegistryValueKind.String));
            var open = new Tree();
            open.Children.Add("command", commandTree);
            var shell = new Tree();
            shell.Children.Add("open", open);
            tree.Children.Add("shell", shell);
            return tree;
        }

        /// <summary>Each association edit and new-key creation has its own recovery record; this is not a transaction.</summary>
        public string CreateShellNew(string extensionPath, string openMode, byte[] data)
        {
            lock(Gate)
            {
                extensionPath = Normalize(extensionPath);
                string path = extensionPath + @"\ShellNew";
                // Preserve disabled entries and refuse to shadow existing registrations.
                if(Exists(path) || Exists(extensionPath + @"\-ShellNew"))
                    throw new IOException("此扩展名已有 ShellNew 或已禁用的新建项，未覆盖。请先刷新并核对。");
                Value original;
                using(var key = Open(extensionPath))
                {
                    if(key == null) throw new IOException("扩展名注册表项不存在，未创建。");
                    original = ReadSingleValue(key, "");
                }
                var tree = new Tree();
                tree.Values.Add(data == null ? EncodeValue("NullFile", "", RegistryValueKind.String)
                    : EncodeValue("Data", data, RegistryValueKind.Binary));
                ValidateTree(tree);
                bool needsAssociation = original == null || string.IsNullOrEmpty(Decode(original)?.ToString());
                string association = null;
                if(needsAssociation)
                {
                    if(string.IsNullOrWhiteSpace(openMode)) throw new ArgumentException("扩展名缺少有效的关联类型。");
                    association = ChangeValue(extensionPath, "", EncodeValue("", openMode, RegistryValueKind.String), "SetValue", false, true, original);
                }
                try { return CreateTree(path, tree); }
                catch(Exception error) when(association != null)
                {
                    bool restored = false;
                    try
                    {
                        if(!Exists(path) && !Exists(extensionPath + @"\-ShellNew"))
                        {
                            RestoreValue(association);
                            restored = true;
                        }
                    }
                    catch(Exception recoveryError)
                    {
                        throw new IOException("新建项未完成，关联自动恢复失败。请核对单值记录：" + association +
                            "\r\n" + recoveryError.Message, new AggregateException(error, recoveryError));
                    }
                    string message = restored ? "新建项未完成，已恢复原关联。" : "新建项可能已部分写入，请核对单值记录：" + association;
                    throw new IOException(message + "\r\n" + error.Message, error);
                }
            }
        }

        /// <summary>Creates an absent key from a checked plan. New HKCR menus explicitly use the current-user classes hive.</summary>
        public string CreateTree(string path, Tree plan) => CreateTree(path, plan, null, null);

        internal string CreateTree(string path, Tree plan, Func<string> prepareFiles, Action<string> restorePreparedFiles)
        {
            lock(Gate)
            {
                path = Normalize(path);
                if(Exists(path)) throw new IOException("新菜单目标已存在，未覆盖。");
                string physical = Parse(path).Hive == RegistryHive.ClassesRoot
                    ? @"HKEY_CURRENT_USER\Software\Classes\" + Parse(path).SubPath : path;
                if(Exists(physical)) throw new IOException("新菜单物理目标已存在，未覆盖。");
                ValidateTree(plan);
                Tree desired = CanonicalCreationTree(plan);
                string file = SaveBackup(new Backup { SchemaVersion = 3, SnapshotKind = "CreatedTree", Operation = "CreateTree",
                    Source = physical, LogicalSource = path, View = View, Tree = desired, KeyExistedBefore = false });
                string relatedFiles = null;
                bool registryWriteStarted = false;
                try
                {
                    if(Exists(path)) throw new IOException("新菜单目标在准备后被创建，未覆盖。");
                    relatedFiles = prepareFiles?.Invoke();
                    if(Exists(path)) throw new IOException("新菜单目标在文件准备后已存在，未覆盖。");
                    using(var key = CreateNew(physical))
                    {
                        registryWriteStarted = true;
                        WriteTree(key, desired);
                    }
                    Tree actual = Capture(physical);
                    if(!SameData(desired, actual)) throw new IOException("新菜单数据校验失败。");
                    if(Parse(path).Hive == RegistryHive.ClassesRoot && ResolveSource(path) != physical)
                        throw new IOException("HKCR 来源在创建时变化，请核对现场。");
                    SaveCreationReceipt(file, new Backup { Source = physical, View = View, Tree = actual, Operation = "CreatedState", RelatedFileBackup = relatedFiles });
                    SaveState(file, "Completed", null);
                    return file;
                }
                catch(Exception error)
                {
                    // A failed preparation can capture unrelated edits in its final snapshot.
                    // Keep that record for inspection, never use it to drive automatic recovery.
                    string fileRecord = relatedFiles ?? (error as FileOperationException)?.BackupPath;
                    if(fileRecord == null) throw Failure(file, error);

                    string details = "关联文件快照需单独核对/恢复：" + fileRecord;
                    Exception cause = error;
                    if(!registryWriteStarted && restorePreparedFiles != null && relatedFiles != null &&
                        FileOperations.Status(relatedFiles) == "Completed")
                    {
                        try
                        {
                            if(!Exists(path) && !Exists(physical))
                            {
                                restorePreparedFiles(relatedFiles);
                                details = "注册表写入尚未开始，关联文件已恢复。文件快照：" + relatedFiles;
                            }
                        }
                        catch(Exception restoreError)
                        {
                            details += "\r\n自动恢复未完成：" + restoreError.Message;
                            cause = new AggregateException(error, restoreError);
                        }
                    }
                    throw Failure(file, new IOException(details + "\r\n" + error.Message, cause));
                }
            }
        }

        /// <summary>Removes only an unchanged tree created by this operation; the removal is itself snapshotted.</summary>
        public string UndoCreation(string file)
        {
            lock(Gate)
            {
                Backup plan = ReadBackup(file);
                if(plan.SnapshotKind != "CreatedTree") throw new InvalidOperationException("此快照不是新建菜单记录。");
                if(plan.View != View) throw new InvalidOperationException("备份与当前注册表视图不一致。");
                if(!Exists(plan.Source)) return null;
                Backup completed = ReadCreationReceipt(file, plan);
                if(!SameSnapshot(completed.Tree, Capture(plan.Source))) throw new IOException("新建菜单的数据或权限已被后续修改，未删除。");
                string undo = SaveBackup(new Backup { Operation = "Delete", Source = plan.Source, LogicalSource = plan.LogicalSource, View = View, Tree = completed.Tree });
                try
                {
                    if(!SameSnapshot(completed.Tree, Capture(plan.Source))) throw new IOException("新建菜单在撤销准备后变化，未删除。");
                    DeleteCore(plan.Source);
                    if(Exists(plan.Source)) throw new IOException("撤销后的删除校验失败。");
                    SaveState(undo, "Completed", null);
                    return undo;
                }
                catch(Exception error) { throw Failure(undo, error); }
            }
        }

        public static bool CanUndoCreation(string file)
        {
            try
            {
                Backup plan = ReadBackup(file);
                if(plan.SnapshotKind != "CreatedTree") return false;
                _ = ReadCreationReceipt(file, plan);
                return true;
            }
            catch(Exception) { return false; }
        }

        static Tree CanonicalCreationTree(Tree tree)
        {
            var result = new Tree();
            foreach(Value value in tree.Values.OrderBy(v => v.Name, StringComparer.Ordinal))
                result.Values.Add(new Value { Name = value.Name, Kind = value.Kind, Data = value.Data.Clone() });
            foreach(var child in tree.Children.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                result.Children.Add(child.Key, CanonicalCreationTree(child.Value));
            return result;
        }

        static void SaveCreationReceipt(string file, Backup actual)
        {
            string receipt = file + ".created.json";
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(actual, JsonOptions);
            using(var stream = new FileStream(receipt, FileMode.CreateNew, FileAccess.Write)) { stream.Write(bytes); stream.Flush(true); }
            using(var stream = new FileStream(receipt + ".sha256", FileMode.CreateNew, FileAccess.Write))
            { stream.Write(System.Text.Encoding.ASCII.GetBytes(Convert.ToHexString(SHA256.HashData(bytes)))); stream.Flush(true); }
            _ = ReadBackup(receipt);
        }

        static Backup ReadCreationReceipt(string file, Backup plan)
        {
            Backup actual = ReadBackup(file + ".created.json");
            if(actual.Operation != "CreatedState" || actual.Source != plan.Source || actual.View != plan.View || !SameData(plan.Tree, actual.Tree))
                throw new InvalidDataException("新建结果记录与计划不匹配，不能撤销删除。");
            return actual;
        }
    }
}
