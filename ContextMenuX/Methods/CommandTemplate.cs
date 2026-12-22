using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace ContextMenuX.Methods
{
    /// <summary>Inspects command templates without launching programs or changing their arguments.</summary>
    public static class CommandTemplate
    {
        internal static string RequireTarget(string program, string arguments)
        {
            if(ContainsLineBreakOrNull(program) || ContainsLineBreakOrNull(arguments))
                throw new InvalidDataException("命令不能包含换行或空字符。");
            program = program?.Trim() ?? "";
            if(program.Length >= 2 && program[0] == '"' && program[program.Length - 1] == '"')
                program = program.Substring(1, program.Length - 2);
            if(string.IsNullOrWhiteSpace(program)) throw new InvalidDataException("命令目标不能为空。");
            if(program.Contains('"')) throw new InvalidDataException("命令目标包含多余的双引号。");
            return program;
        }

        internal static void RequireCommand(string template)
        {
            if(!TrySplit(template, out string program, out string arguments) || program.Contains('"'))
                throw new InvalidDataException("无法识别命令目标，请检查程序路径及引号。");
            if(ContainsLineBreakOrNull(template) || string.IsNullOrWhiteSpace(program))
                throw new InvalidDataException("命令目标不能为空，命令不能包含换行或空字符。");
        }

        internal static bool ContainsLineBreakOrNull(string text) => text?.IndexOfAny(new[] { '\r', '\n', '\0' }) >= 0;

        public static string Compose(string program, string arguments)
        {
            program = (program ?? "").Trim();
            if(program.Length >= 2 && program[0] == '"' && program[program.Length - 1] == '"')
                program = program.Substring(1, program.Length - 2);
            if(program.Length == 0) return arguments ?? "";
            // Expansion can introduce spaces even when the stored path has none.
            string command = "\"" + program + "\"";
            return string.IsNullOrWhiteSpace(arguments) ? command : command + " " + arguments;
        }

        public static bool TrySplit(string template, out string program, out string arguments)
        {
            program = arguments = "";
            string text = (template ?? "").TrimStart();
            if(text.Length == 0) return false;
            int end;
            if(text[0] == '"')
            {
                end = text.IndexOf('"', 1);
                if(end < 0 || (end + 1 < text.Length && !char.IsWhiteSpace(text[end + 1]))) return false;
                program = text.Substring(1, end - 1);
                arguments = text.Substring(end + 1).TrimStart();
            }
            else
            {
                end = 0;
                while(end < text.Length && !char.IsWhiteSpace(text[end])) end++;
                program = text.Substring(0, end);
                arguments = text.Substring(end).TrimStart();
            }
            return program.Length > 0;
        }

        public static string ResolveProgram(string program)
        {
            string expanded = Environment.ExpandEnvironmentVariables(program ?? "");
            try
            {
                if(Path.IsPathFullyQualified(expanded)) return File.Exists(expanded) ? expanded : null;
                // Avoid current-directory lookup: it can resolve an unrelated executable.
                if(expanded.IndexOfAny(new[] { '\\', '/' }) >= 0) return null;
                foreach(string directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
                {
                    string root = directory.Trim().Trim('"');
                    if(!Path.IsPathFullyQualified(root)) continue;
                    foreach(string suffix in Path.HasExtension(expanded) ? new[] { "" } : new[] { "", ".exe", ".com" })
                    {
                        string candidate = Path.Combine(root, expanded + suffix);
                        if(File.Exists(candidate)) return candidate;
                    }
                }
            }
            catch(ArgumentException) { }
            catch(NotSupportedException) { }
            return null;
        }

        public static string[] Inspect(string template, string workingDirectory = null)
        {
            var messages = new List<string>();
            if(!TrySplit(template, out string program, out string arguments))
            {
                messages.Add("无法识别程序路径。请用双引号包住完整路径，并在参数前添加空格。");
                return messages.ToArray();
            }
            if(template.IndexOfAny(new[] { '\r', '\n', '\0' }) >= 0)
                messages.Add("命令包含换行或空字符，请检查模板。");
            if(program.Contains("\"")) messages.Add("程序路径包含多余的双引号。");
            if(ResolveProgram(program) == null)
                messages.Add("未找到程序：" + program + "。请检查路径、环境变量或 PATH；特殊 Shell 命令可能无法静态识别。");
            if(!template.TrimStart().StartsWith("\"", StringComparison.Ordinal)
                && Environment.ExpandEnvironmentVariables(program).IndexOfAny(new[] { ' ', '\t' }) >= 0)
                messages.Add("环境变量展开后的程序路径包含空格，请给程序路径加双引号。");
            bool inQuotes = false;
            bool unquotedPlaceholder = false;
            for(int index = 0; index < arguments.Length; index++)
            {
                if(arguments[index] == '"') inQuotes = !inQuotes;
                if(!inQuotes && arguments[index] == '%' && index + 1 < arguments.Length
                    && "1vVlL".IndexOf(arguments[index + 1]) >= 0
                    && (index + 2 == arguments.Length || (!char.IsLetterOrDigit(arguments[index + 2])
                        && arguments[index + 2] != '_' && arguments[index + 2] != '%')))
                    unquotedPlaceholder = true;
            }
            if(unquotedPlaceholder) messages.Add("路径占位符建议写成 \"%1\" 或 \"%V\"，避免带空格的路径被拆开。");
            if(inQuotes) messages.Add("参数中存在未配对的双引号，请按目标程序的参数规则检查。");
            if(!string.IsNullOrWhiteSpace(workingDirectory)
                && !ShellCommand.HasPathSlot(workingDirectory)
                && !Directory.Exists(Environment.ExpandEnvironmentVariables(workingDirectory)))
                messages.Add("工作目录不存在或不可访问。");
            return messages.ToArray();
        }

        public static string Preview(string template, string sampleObject, string sampleDirectory)
        {
            // A textual illustration only. Leave environment variables, %*, and unknown tokens intact.
            return Regex.Replace(template ?? "", @"%[1vVlL](?![\w%])", match =>
                match.Value.Equals("%V", StringComparison.OrdinalIgnoreCase) ? sampleDirectory : sampleObject);
        }
    }
}
