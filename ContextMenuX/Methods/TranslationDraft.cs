using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ContextMenuX.Methods
{
    /// <summary>Holds one complete translation, so saving never depends on which entries were viewed.</summary>
    sealed class TranslationDraft
    {
        private sealed class Entry
        {
            public string Reference = string.Empty;
            public string Text = string.Empty;
        }

        private readonly Dictionary<string, Dictionary<string, Entry>> sections;

        public TranslationDraft(IniReader template) =>
            sections = template.Sections.ToDictionary(section => section,
                section => template.GetSectionKeys(section).ToDictionary(key => key, _ => new Entry(),
                    StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);

        /// <summary>Adopts every entry of an existing translation, except entries already edited here.</summary>
        public void LoadReference(IniReader source)
        {
            foreach(var section in sections)
                foreach(var item in section.Value)
                {
                    string text = source.GetValue(section.Key, item.Key);
                    if(item.Value.Text == item.Value.Reference) item.Value.Text = text;
                    item.Value.Reference = text;
                }
        }

        public bool HasKeys(string section) => sections[section].Count > 0;
        public string GetReference(string section, string key) => sections[section][key].Reference;
        public string GetText(string section, string key) => sections[section][key].Text;
        public void SetText(string section, string key, string text) => sections[section][key].Text = text;

        /// <summary>Publishes a complete file; an existing one is kept in the file history first.</summary>
        public void Save(string path)
        {
            var contents = new StringBuilder();
            foreach(var section in sections)
            {
                contents.Append($"[{section.Key}]\r\n");
                foreach(var item in section.Value) contents.Append($"{item.Key} = {item.Value.Text}\r\n");
                contents.Append("\r\n");
            }
            string temp = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)), Guid.NewGuid().ToString("N") + ".tmp");
            FileOperations.CheckSafePath(temp);
            try
            {
                File.WriteAllText(temp, contents.ToString(), Encoding.Unicode);
                GuardedFiles.Run("Language.Translate", new[] { path }, () => File.Move(temp, path, true));
            }
            finally { File.Delete(temp); }
        }
    }
}
