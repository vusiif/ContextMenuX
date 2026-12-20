using System;
using System.Collections.Generic;
using System.IO;

namespace ContextMenuX.Methods
{
    public sealed class IniWriter
    {
        public IniWriter() { }

        public IniWriter(string filePath) => FilePath = filePath;

        public string FilePath { get; set; }
        public bool DeleteFileWhenEmpty { get; set; }

        public void SetValue(string section, string key, object value) => SetValue(section, key, value?.ToString());

        public void SetValue(string section, string key, string value)
        {
            if(section == null) return;
            ValidateEntry(section, key, value);
            string path = Path.GetFullPath(FilePath);
            lock(IniFileStorage.WriteGate)
            {
                var file = IniFileStorage.Read(path);
                List<string> lines = file.ReadLines();
                FindEntry(lines, section, key, out int sectionRow, out int nextSection, out int keyRow);

                if(sectionRow == -1)
                {
                    if(key == null || value == null) return;
                    if(lines.Count > 0 && lines[^1].Length != 0) lines.Add(string.Empty);
                    lines.Add($"[{section}]");
                    lines.Add($"{key}={value}");
                }
                else if(key == null)
                {
                    lines.RemoveRange(sectionRow, nextSection - sectionRow);
                }
                else if(keyRow == -1)
                {
                    if(value == null) return;
                    lines.Insert(nextSection, $"{key}={value}");
                }
                else if(value == null)
                {
                    lines.RemoveAt(keyRow);
                }
                else
                {
                    int equals = lines[keyRow].IndexOf('=');
                    if(lines[keyRow].Substring(equals + 1).Trim() == value.Trim()) return;
                    lines[keyRow] = lines[keyRow].Substring(0, equals + 1) + value;
                }

                if(DeleteFileWhenEmpty && lines.TrueForAll(string.IsNullOrWhiteSpace)) file.Delete();
                else file.Save(lines);
            }
        }

        internal static void ValidateEntry(string section, string key, string value)
        {
            if(string.IsNullOrWhiteSpace(section) || section.AsSpan().IndexOfAny(']', '\r', '\n') >= 0 || section.Contains('\0'))
                throw new ArgumentException("INI 节名无效。", nameof(section));
            if(key != null && !IsValidKey(key))
                throw new ArgumentException("INI 键名无效。", nameof(key));
            if(value != null && value.AsSpan().IndexOfAny('\r', '\n', '\0') >= 0)
                throw new ArgumentException("INI 值不能包含换行或空字符。", nameof(value));
        }

        internal static bool IsValidKey(string key) => !string.IsNullOrWhiteSpace(key) && key.Trim() == key
            && key[0] is not ('[' or ';' or '#') && key.AsSpan().IndexOfAny('=', '\r', '\n') < 0 && !key.Contains('\0');

        public void DeleteKey(string section, string key) => SetValue(section, key, null);

        public void DeleteSection(string section) => SetValue(section, null, null);

        public string GetValue(string section, string key)
        {
            if(section == null || key == null || string.IsNullOrWhiteSpace(FilePath)) return string.Empty;
            string path = Path.GetFullPath(FilePath);
            lock(IniFileStorage.WriteGate)
            {
                List<string> lines = IniFileStorage.Read(path).ReadLines();
                FindEntry(lines, section, key, out _, out _, out int keyRow);
                if(keyRow < 0) return string.Empty;
                string line = lines[keyRow];
                return line.Substring(line.IndexOf('=') + 1).Trim();
            }
        }

        private static void FindEntry(List<string> lines, string section, string key,
            out int sectionRow, out int nextSection, out int keyRow)
        {
            sectionRow = -1;
            nextSection = lines.Count;
            keyRow = -1;
            for(int i = 0; i < lines.Count; i++)
            {
                ReadOnlySpan<char> line = lines[i].AsSpan().Trim();
                if(line.IsEmpty || line[0] is ';' or '#') continue;
                if(line[0] == '[')
                {
                    if(sectionRow >= 0)
                    {
                        nextSection = i;
                        break;
                    }
                    int close = line.IndexOf(']');
                    if(close > 0 && line.Slice(1, close - 1).Equals(section.AsSpan(), StringComparison.OrdinalIgnoreCase))
                        sectionRow = i;
                }
                else if(sectionRow >= 0 && key != null && keyRow < 0)
                {
                    int equals = line.IndexOf('=');
                    if(equals >= 0 && line.Slice(0, equals).TrimEnd().Equals(key.AsSpan(), StringComparison.OrdinalIgnoreCase))
                        keyRow = i;
                }
            }
        }
    }
}
