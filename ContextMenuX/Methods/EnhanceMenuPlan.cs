using ContextMenuX.Controls;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;

namespace ContextMenuX.Methods
{
    /// <summary>Builds a bounded menu and script plan without writing registry keys or files.</summary>
    internal sealed class EnhanceMenuPlan
    {
        internal RegistryTreeOperations.Tree Tree { get; private set; }
        readonly Dictionary<string, byte[]> scripts = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        internal IEnumerable<string> ScriptPaths => scripts.Keys;
        internal string FirstScript => scripts.Keys.FirstOrDefault();
        int nodes;

        internal static EnhanceMenuPlan Build(XmlNode node)
        {
            var plan = new EnhanceMenuPlan();
            plan.Tree = plan.BuildTree(node, 0);
            return plan;
        }

        internal string WriteScripts()
        {
            if(scripts.Count == 0) return null;
            return GuardedFiles.Run("Enhance.CreateScripts", scripts.Keys.ToArray(), () =>
            {
                string directory = Path.GetDirectoryName(FirstScript);
                FileOperations.CheckSafePath(directory);
                Directory.CreateDirectory(directory);
                var staged = new List<(string Temporary, string Target, bool Exists)>();
                int published = 0;
                try
                {
                    // Prepare the whole batch before publishing the first script.
                    foreach(var file in scripts)
                    {
                        FileOperations.CheckSafePath(file.Key);
                        bool exists = File.Exists(file.Key);
                        if(exists)
                        {
                            if((File.GetAttributes(file.Key) & (FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System)) != 0)
                                throw new IOException("脚本具有只读、隐藏或系统属性，未覆盖：" + file.Key);
                            using var probe = File.Open(file.Key, FileMode.Open, FileAccess.Write, FileShare.None);
                        }
                        string temporary = Path.Combine(directory, ".contextmenux-" + Guid.NewGuid().ToString("N") + ".tmp");
                        using var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                        staged.Add((temporary, file.Key, exists));
                        stream.Write(file.Value);
                        stream.Flush(true);
                    }
                    foreach(var item in staged)
                    {
                        FileOperations.CheckSafePath(item.Target);
                        if(item.Exists) File.Replace(item.Temporary, item.Target, null);
                        else File.Move(item.Temporary, item.Target);
                        published++;
                    }
                }
                finally
                {
                    foreach(var item in staged.Skip(published))
                    {
                        try { FileOperations.CheckSafePath(item.Temporary); File.Delete(item.Temporary); }
                        catch(Exception error) when(error is IOException or UnauthorizedAccessException)
                        { System.Diagnostics.Trace.WriteLine(error); }
                    }
                }
            });
        }

        internal string Create(string path)
        {
            if(Tree == null) return null;
            return RegistryEx.CreateTree(path, Tree, WriteScripts, backup => GuardedFiles.History.Restore(backup));
        }

        static bool Applies(XmlNode node) => node is XmlElement && XmlDicHelper.FileExists(node)
            && XmlDicHelper.JudgeCulture(node) && XmlDicHelper.JudgeOSVersion(node);

        RegistryTreeOperations.Tree BuildTree(XmlNode node, int depth)
        {
            if(!Applies(node)) return null;
            if(depth > 16 || ++nodes > 1024) throw new InvalidDataException("增强菜单计划超出 16 层或 1024 项限制。");
            var tree = new RegistryTreeOperations.Tree();
            string defaultValue = ((XmlElement)node).GetAttribute("Default");
            if(!string.IsNullOrWhiteSpace(defaultValue))
            {
                defaultValue = Environment.ExpandEnvironmentVariables(defaultValue);
                if(node.Name == "Command") CommandTemplate.RequireCommand(defaultValue);
                Put(tree, "", defaultValue, RegistryValueKind.String);
            }
            XmlNode values = node.SelectSingleNode("Value");
            if(Applies(values))
            {
                foreach(XmlNode value in values.ChildNodes)
                {
                    if(!Applies(value)) continue;
                    foreach(XmlAttribute attribute in value.Attributes)
                    {
                        switch(value.Name)
                        {
                            case "REG_SZ": Put(tree, attribute.Name, Environment.ExpandEnvironmentVariables(attribute.Value), RegistryValueKind.String); break;
                            case "REG_EXPAND_SZ": Put(tree, attribute.Name, attribute.Value, RegistryValueKind.ExpandString); break;
                            case "REG_BINARY": Put(tree, attribute.Name, XmlDicHelper.ConvertToBinary(attribute.Value), RegistryValueKind.Binary); break;
                            case "REG_DWORD": Put(tree, attribute.Name, Convert.ToInt32(attribute.Value, attribute.Value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? 16 : 10), RegistryValueKind.DWord); break;
                        }
                    }
                }
            }
            if(node.Name == "Command" && string.IsNullOrWhiteSpace(defaultValue))
            {
                // DelegateExecute registrations can use an empty default value in place of an executable.
                bool delegates = node.SelectSingleNode("FileName | Arguments | ShellExecute") == null
                    && tree.Values.Any(value => value.Name.Equals("DelegateExecute", StringComparison.OrdinalIgnoreCase)
                        && value.Kind is RegistryValueKind.String or RegistryValueKind.ExpandString
                        && Guid.TryParse(value.Data.GetString(), out _));
                Put(tree, "", delegates ? "" : BuildCommand(node), RegistryValueKind.String);
            }
            XmlNode children = node.SelectSingleNode("SubKey");
            if(children != null)
                foreach(XmlNode child in children.ChildNodes)
                {
                    var subTree = BuildTree(child, depth + 1);
                    if(subTree == null) continue;
                    string key = tree.Children.Keys.FirstOrDefault(name => name.Equals(child.Name, StringComparison.OrdinalIgnoreCase));
                    if(key == null) tree.Children.Add(child.Name, subTree);
                    else Merge(tree.Children[key], subTree);
                }
            return tree;
        }

        static void Put(RegistryTreeOperations.Tree tree, string name, object data, RegistryValueKind kind)
        {
            var value = RegistryTreeOperations.EncodeValue(name, data, kind);
            tree.Values.RemoveAll(old => old.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            tree.Values.Add(value);
        }

        static void Merge(RegistryTreeOperations.Tree target, RegistryTreeOperations.Tree overlay)
        {
            foreach(var value in overlay.Values)
            {
                target.Values.RemoveAll(old => old.Name.Equals(value.Name, StringComparison.OrdinalIgnoreCase));
                target.Values.Add(value);
            }
            foreach(var child in overlay.Children)
            {
                string key = target.Children.Keys.FirstOrDefault(name => name.Equals(child.Key, StringComparison.OrdinalIgnoreCase));
                if(key == null) target.Children.Add(child.Key, child.Value);
                else Merge(target.Children[key], child.Value);
            }
        }

        string BuildCommand(XmlNode node)
        {
            var fileNode = (XmlElement)node.SelectSingleNode("FileName");
            var argumentNode = (XmlElement)node.SelectSingleNode("Arguments");
            string file = fileNode?.InnerText.Trim();
            string arguments = argumentNode?.InnerText.Trim();
            if(string.IsNullOrEmpty(file)) file = PlanScripts(fileNode);
            if(string.IsNullOrEmpty(arguments))
            {
                arguments = PlanScripts(argumentNode);
                if(arguments.Length > 0) arguments = CommandTemplate.Compose(arguments, null);
            }
            file = Environment.ExpandEnvironmentVariables(file);
            arguments = Environment.ExpandEnvironmentVariables(arguments);
            arguments = argumentNode?.GetAttribute("Prefix") + arguments + argumentNode?.GetAttribute("Suffix");
            var shellExecute = (XmlElement)node.SelectSingleNode("ShellExecute");
            if(shellExecute == null) return CommandTemplate.Compose(CommandTemplate.RequireTarget(file, arguments), arguments);
            string verb = shellExecute.HasAttribute("Verb") ? shellExecute.GetAttribute("Verb") : "open";
            int style = 1;
            if(shellExecute.HasAttribute("WindowStyle") && !int.TryParse(shellExecute.GetAttribute("WindowStyle"), out style))
                throw new InvalidDataException("ShellExecute 窗口样式必须是整数。");
            return ShellExecuteDialog.GetCommand(file, arguments, verb, style, Environment.ExpandEnvironmentVariables(shellExecute.GetAttribute("Directory")));
        }

        string PlanScripts(XmlNode parent)
        {
            string first = "";
            if(parent == null) return first;
            foreach(XmlElement file in parent.SelectNodes("CreateFile"))
            {
                if(!Applies(file)) continue;
                string name = file.GetAttribute("FileName");
                if(string.IsNullOrWhiteSpace(name) || name.EndsWith(".", StringComparison.Ordinal) || name.EndsWith(" ", StringComparison.Ordinal)
                    || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || Path.GetFileName(name) != name)
                    throw new InvalidDataException("增强菜单脚本必须使用 Programs 目录内的单个文件名。");
                string path = Path.Combine(AppConfig.ProgramsDir, name);
                bool batch = new[] { ".bat", ".cmd" }.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase);
                Encoding encoding = batch ? (Encoding)(CodePagesEncodingProvider.Instance.GetEncoding(0) ?? Encoding.Default).Clone() : Encoding.Unicode;
                if(batch) encoding.EncoderFallback = EncoderFallback.ExceptionFallback;
                string content = file.GetAttribute("Content");
                byte[] preamble = batch ? Array.Empty<byte>() : encoding.GetPreamble();
                byte[] bytes;
                try
                {
                    if(encoding.GetByteCount(content) + preamble.Length > 16 * 1024 * 1024) throw new InvalidDataException("脚本超过 16 MiB 限制。");
                    bytes = encoding.GetBytes(content);
                    if(encoding.GetString(bytes) != content) throw new InvalidDataException("脚本无法无损编码：" + name);
                }
                catch(EncoderFallbackException error)
                {
                    throw new InvalidDataException($"脚本 {name} 含有系统代码页 {encoding.CodePage} 无法表示的字符。", error);
                }
                if(preamble.Length != 0) bytes = preamble.Concat(bytes).ToArray();
                if(scripts.TryGetValue(path, out var existing) && !existing.SequenceEqual(bytes)) throw new InvalidDataException("同一计划内的脚本内容冲突：" + name);
                scripts[path] = bytes;
                if(scripts.Count > 32) throw new InvalidDataException("增强菜单脚本超过 32 个限制。");
                if(first.Length == 0) first = path;
            }
            return first;
        }
    }
}
