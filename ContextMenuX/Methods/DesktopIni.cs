using ContextMenuX.Methods;
using System.IO;

namespace ContextMenuX.Methods
{
    static class DesktopIni
    {
        private const string LocalizedFileNames = "LocalizedFileNames";

        public static string GetDesktopIniPath(string filePath)
        {
            if(string.IsNullOrWhiteSpace(filePath)) return null;
            string directory = Path.GetDirectoryName(filePath);
            return Path.Combine(string.IsNullOrEmpty(directory) ? "." : directory, "desktop.ini");
        }

        public static void DeleteLocalizedFileNames(string filePath)
        {
            string iniPath = GetDesktopIniPath(filePath);
            if(iniPath == null) return;
            string fileName = Path.GetFileName(filePath);
            // Names that cannot be represented as INI keys have no entry to remove.
            if(IniWriter.IsValidKey(fileName)) new IniWriter(iniPath).DeleteKey(LocalizedFileNames, fileName);
        }

        public static void SetLocalizedFileNames(string filePath, string name)
        {
            string iniPath = GetDesktopIniPath(filePath);
            if(iniPath == null) return;
            IniWriter writer = new IniWriter(iniPath);
            string fileName = Path.GetFileName(filePath);
            writer.SetValue(LocalizedFileNames, fileName, name);
        }

        internal static void ValidateLocalizedFileName(string filePath, string name) =>
            IniWriter.ValidateEntry(LocalizedFileNames, Path.GetFileName(filePath), name);

        public static string GetLocalizedFileNames(string filePath, bool translate = false)
        {
            IniWriter writer = new IniWriter(GetDesktopIniPath(filePath));
            string fileName = Path.GetFileName(filePath);
            string name = writer.GetValue(LocalizedFileNames, fileName);
            if(translate) name = ResourceString.GetDirectString(name);
            return name;
        }
    }
}
