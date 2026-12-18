using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace ContextMenuX.Methods
{
    internal static class ShellCommandMigration
    {
        private const string LegacyPrefix = "mshta vbscript:createobject(\"shell.application\").shellexecute(";
        private const string LegacySuffix = ")(close)";

        internal static bool TryReadLegacy(string template, out ShellCommand command)
        {
            command = null;
            if(template == null || !template.StartsWith(LegacyPrefix, StringComparison.OrdinalIgnoreCase)
                || !template.EndsWith(LegacySuffix, StringComparison.OrdinalIgnoreCase)
                || template.Length < LegacyPrefix.Length + LegacySuffix.Length
                || template.AsSpan().IndexOfAny('\r', '\n', '\0') >= 0)
                return false;

            ReadOnlySpan<char> fields = template.AsSpan(LegacyPrefix.Length, template.Length - LegacyPrefix.Length - LegacySuffix.Length);
            if(!TryReadString(ref fields, out string fileName) || string.IsNullOrWhiteSpace(fileName)
                || !TryReadString(ref fields, out string arguments) || !TryReadString(ref fields, out string directory)
                || !TryReadString(ref fields, out string verb)
                || !int.TryParse(fields, NumberStyles.None, CultureInfo.InvariantCulture, out int windowStyle)
                || windowStyle > 11 || !fields.SequenceEqual(windowStyle.ToString(CultureInfo.InvariantCulture).AsSpan()))
                return false;

            command = new ShellCommand(fileName, arguments, verb, windowStyle, directory);
            return true;
        }

        internal static bool TryReadLauncher(string template, out string launcher, out ShellCommand command)
        {
            command = null;
            if(!CommandTemplate.TrySplit(template, out launcher, out string arguments)
                || !string.Equals(Path.GetFileName(launcher), ShellCommand.LauncherFileName, StringComparison.OrdinalIgnoreCase)
                || !ShellCommand.TryDecodeTemplate(arguments, out ShellCommand decoded)
                || !string.Equals(arguments, decoded.Encode(), StringComparison.Ordinal))
                return false;

            command = decoded;
            return true;
        }

        private static bool TryReadString(ref ReadOnlySpan<char> fields, out string value)
        {
            value = null;
            if(fields.IsEmpty || fields[0] != '"') return false;

            var text = new StringBuilder();
            for(int index = 1; index < fields.Length; index++)
            {
                char current = fields[index];
                if(current != '"')
                {
                    text.Append(current);
                    continue;
                }
                if(++index == fields.Length) return false;
                if(fields[index] == '"')
                {
                    text.Append('"');
                    continue;
                }
                if(fields[index] != ',') return false;
                value = text.ToString();
                fields = fields.Slice(index + 1);
                return true;
            }
            return false;
        }
    }
}
