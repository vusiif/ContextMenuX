using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ContextMenuX.Methods
{
    internal sealed record ShellCommand(string FileName, string Arguments, string Verb, int WindowStyle, string Directory)
    {
        internal const string LauncherFileName = "ContextMenuX.ShellLauncher.exe";
        internal const string RestartSwitch = "--restart";
        private const string ArgumentSeparator = " |*| ";
        private static readonly Regex Placeholder = new Regex(@"%(?:[0-9LlVvWw](?![\w%])|\*)", RegexOptions.CultureInvariant);
        private static readonly Regex PathToken = new Regex(Placeholder + @"|%[^%\\/:*?""<>|\r\n]+%", RegexOptions.CultureInvariant);

        internal static bool HasPathSlot(string text) => Placeholder.IsMatch(text);

        internal string Encode()
        {
            var commandLine = new StringBuilder(Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(this)));
            // A suffix preserves drive roots and other paths ending in a backslash through Windows argument splitting.
            foreach(string slot in GetPathSlots())
                commandLine.Append(" \"").Append(slot).Append("x\"");
            if(Fields().Any(text => text.Contains("%*", StringComparison.Ordinal)))
                commandLine.Append(ArgumentSeparator).Append("%*");
            return commandLine.ToString();
        }

        internal static ShellCommand Decode(string payload)
        {
            var command = JsonSerializer.Deserialize<ShellCommand>(Convert.FromBase64String(payload));
            if(command == null || command.FileName == null || command.Arguments == null || command.Verb == null || command.Directory == null)
                throw new FormatException("The shell command is incomplete.");
            return command;
        }

        internal static bool TryDecodeTemplate(string arguments, out ShellCommand command)
        {
            command = null;
            try
            {
                int end = arguments.IndexOf(' ');
                command = Decode(end < 0 ? arguments : arguments.Substring(0, end));
                return true;
            }
            catch(Exception ex) when(ex is FormatException or JsonException)
            {
                return false;
            }
        }

        internal ShellCommand Expand(string[] arguments, string commandLine)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            int index = 1;
            foreach(string slot in GetPathSlots())
            {
                if(index >= arguments.Length || !arguments[index].EndsWith('x'))
                    throw new FormatException("A shell path argument is missing.");
                string value = arguments[index++];
                values.Add(slot, value.Substring(0, value.Length - 1));
            }
            if(Fields().Any(text => text.Contains("%*", StringComparison.Ordinal)))
            {
                int rest = commandLine.IndexOf(ArgumentSeparator, StringComparison.Ordinal);
                if(rest >= 0) values.Add("%*", commandLine.Substring(rest + ArgumentSeparator.Length));
                else if(commandLine.EndsWith(ArgumentSeparator.TrimEnd(), StringComparison.Ordinal)) values.Add("%*", "");
                else throw new FormatException("The shell argument separator is missing.");
            }

            string ExpandField(string text) => Placeholder.Replace(text, match =>
                values.TryGetValue(match.Value, out string value) ? value : match.Value);
            // Expand only template paths. Never reinterpret percent signs in Explorer-supplied data.
            string ExpandPath(string text) => PathToken.Replace(text, match =>
                values.TryGetValue(match.Value, out string value) ? value : Environment.ExpandEnvironmentVariables(match.Value));
            return new ShellCommand(ExpandPath(FileName), ExpandField(Arguments), ExpandField(Verb),
                WindowStyle, ExpandPath(Directory));
        }

        private string[] GetPathSlots() =>
            Fields().SelectMany(text => Placeholder.Matches(text).Select(match => match.Value))
                .Where(slot => slot != "%*").Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        private string[] Fields() => new[] { FileName, Arguments, Verb, Directory };
    }
}
