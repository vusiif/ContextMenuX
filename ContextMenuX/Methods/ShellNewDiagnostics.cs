using Microsoft.Win32;
using System;
using System.IO;
using System.Linq;

namespace ContextMenuX.Methods
{
    public partial class RegistryTreeOperations
    {
        internal sealed record ShellNewConflict(string Report, Action VerifyOther);
        internal sealed record ShellNewName(string Report, string Target = null, string Suggestion = null,
            Action<string> Repair = null);

        private static string AlternateMenu(string path)
        {
            string name = RegistryEx.GetKeyName(path);
            string other = name.Equals("ShellNew", StringComparison.OrdinalIgnoreCase) ? "-ShellNew"
                : name.Equals("-ShellNew", StringComparison.OrdinalIgnoreCase) ? "ShellNew"
                : throw new IOException("无法识别新建项路径。");
            return RegistryEx.GetParentPath(path) + "\\" + other;
        }

        internal ShellNewConflict CompareShellNew(string path)
        {
            string other = AlternateMenu(path);
            if(!Exists(other)) return null;
            string currentSource = ResolveSource(path), otherSource = ResolveSource(other);
            Tree current = Capture(currentSource), alternate = Capture(otherSource);
            bool same = SameData(current, alternate);
            string comparison = !same ? "两项的数据不同，请先分别导出核对。"
                : !SameSnapshot(current, alternate) ? "两项的数据相同，权限不同。"
                : "两项的数据和权限相同。";
            string report = $"同一位置存在启用和禁用两项。{comparison}\r\n"
                + $"选中项　{currentSource}\r\n另一项　{otherSource}";
            if(!same)
            {
                var differences = Differences(current, alternate, "").Take(6).ToList();
                report += "\r\n差异位置　" + string.Join("、", differences.Take(5)) + (differences.Count > 5 ? "…" : "");
            }
            return new ShellNewConflict(report, () =>
            {
                if(ResolveSource(other) != otherSource || !SameSnapshot(alternate, Capture(otherSource)))
                    throw new IOException("准备保留的另一项已变化，请刷新后重新核对。");
            });
        }

        private static System.Collections.Generic.IEnumerable<string> Differences(Tree left, Tree right, string prefix)
        {
            var a = left.Values.ToDictionary(v => v.Name);
            var b = right.Values.ToDictionary(v => v.Name);
            foreach(string name in a.Keys.Union(b.Keys))
                if(!a.TryGetValue(name, out var x) || !b.TryGetValue(name, out var y) || !SameRegistryValue(x, y))
                    yield return prefix + (name == "" ? "（默认）" : name);
            foreach(string key in left.Children.Keys.Union(right.Children.Keys))
            {
                string child = prefix + key + "\\";
                if(!left.Children.TryGetValue(key, out var x) || !right.Children.TryGetValue(key, out var y))
                    yield return child;
                else foreach(string difference in Differences(x, y, child)) yield return difference;
            }
        }

        private static bool ValidName(string value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 255
            && !value.TrimStart().StartsWith("@") && !value.Any(char.IsControl);

        internal static void ValidateShellNewName(string value)
        {
            if(!ValidName(value)) throw new IOException("请输入 1 至 255 个字符的普通名称，不能以 @ 开头或包含控制字符。");
        }

        internal ShellNewName InspectShellNewName(string extensionPath, string menuPath)
        {
            string extension = RegistryEx.GetKeyName(extensionPath);
            using var ext = Open(extensionPath);
            using var menu = Open(menuPath) ?? throw new IOException("新建项已不存在，请刷新。");
            string mode = ext?.GetValue("", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
            string report = $"扩展名　{extension}\r\n注册位置　{menuPath}\r\n"
                + $"新建项的值　{string.Join("、", menu.GetValueNames().Where(n => n.Length > 0))}\r\n";
            if(string.IsNullOrWhiteSpace(mode) || mode.Length > 255 || mode.Contains('\\') || mode.Contains('/')
                || mode.Any(char.IsControl) || mode.StartsWith(".") || ext.GetValueKind("") != RegistryValueKind.String)
                return new ShellNewName(report + "缺少有效的默认文件类型关联，无法补全名称。");

            string typePath = RegistryEx.GetParentPath(extensionPath) + "\\" + mode;
            using var type = Open(typePath);
            report += $"文件类型　{mode}\r\n";
            if(type == null) return new ShellNewName(report + "文件类型注册项不存在，无法补全名称。");
            const RegistryValueOptions raw = RegistryValueOptions.DoNotExpandEnvironmentNames;
            object original = type.GetValue("", null, raw);
            string friendly = type.GetValue("FriendlyTypeName", null, raw) as string;
            report += $"FriendlyTypeName　{Display(friendly)}\r\n默认名称　{Display(original as string)}\r\n";
            if(original != null && original is not string)
                return new ShellNewName(report + "默认值不是字符串，不能作为名称修改。");
            if(!string.IsNullOrWhiteSpace(original as string))
                return new ShellNewName(report + "文件类型已有默认名称，无需补全。");

            report += "默认名称为空。部分文件管理器可能无法显示此项。\r\n";
            if(!extension.StartsWith(".") || extension.Length < 2 || extension.Any(char.IsControl)
                || !(menuPath.Equals(extensionPath + @"\ShellNew", StringComparison.OrdinalIgnoreCase)
                    || menuPath.Equals($@"{extensionPath}\{mode}\ShellNew", StringComparison.OrdinalIgnoreCase))
                || Exists(AlternateMenu(menuPath)) || !Exists(typePath + @"\shell\open\command"))
                return new ShellNewName(report + "只允许为单独启用且具有打开命令的文件类型补全名称。");

            // Read the effective association from the merged view. Both names of the target ProgID
            // must come from one physical source. The extension may also have user-level overrides.
            try
            {
                var target = BeginValueEdit(typePath, "", true);
                var label = BeginValueEdit(typePath, "FriendlyTypeName", true);
                if(target.Physical != label.Physical)
                    throw new InvalidOperationException("默认名称与 FriendlyTypeName 分属用户和机器注册，请先明确物理来源。");
                if(!string.IsNullOrWhiteSpace(target.Text) || label.Data as string != friendly
                    || original as string != target.Text)
                    throw new IOException("文件类型已变化，请刷新。");
                string stamp = RegistrationStamp(menuPath);
                string suggestion = ValidName(friendly) && label.Before.Kind == RegistryValueKind.String ? friendly : "";
                return new ShellNewName(report, target.Physical, suggestion, value =>
                {
                    ValidateShellNewName(value);
                    lock(Gate)
                    {
                        using var current = Open(extensionPath);
                        if(current?.GetValue("", null, raw) as string != mode || current.GetValueKind("") != RegistryValueKind.String
                            || Exists(AlternateMenu(menuPath)) || RegistrationStamp(menuPath) != stamp
                            || !Exists(typePath + @"\shell\open\command"))
                            throw new IOException("文件关联或新建项已变化，请刷新后重试。");
                        SaveEdits(new ValueChange(label, label.Before), target.TextChange(typePath, value));
                    }
                });
            }
            catch(Exception error) when(error is IOException or InvalidOperationException or UnauthorizedAccessException)
            {
                return new ShellNewName(report + "无法安全补全名称。\r\n" + error.Message);
            }

            static string Display(string text) => string.IsNullOrWhiteSpace(text) ? "（空）"
                : new string(text.Take(256).Select(c => char.IsControl(c) ? ' ' : c).ToArray());
        }
    }
}
