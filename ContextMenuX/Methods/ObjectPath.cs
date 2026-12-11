using ContextMenuX.Methods;
using Microsoft.Win32;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ContextMenuX.Methods
{
    static class ObjectPath
    {
        /// <summary>路径类型</summary>
        public enum PathType { File, Directory, Registry }
        private const string RegAppPath = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths";
        private const string ShellExecuteCommand = "mshta vbscript:createobject(\"shell.application\").shellexecute(\"";

        private static readonly char[] IllegalChars = { '/', '*', '?', '\"', '<', '>', '|' };
        private static readonly List<string> IgnoreCommandParts = new List<string> { "", "%1", "%v" };

        /// <summary>根据文件名获取完整的文件路径</summary>
        /// <remarks>fileName为Win+R、注册表等可直接使用的文件名</remarks>
        /// <param name="fileName">文件名</param>
        /// <returns>成功提取返回true, fullPath为现有文件路径; 否则返回false, fullPath为null</returns>
        public static bool GetFullFilePath(string fileName, out string fullPath)
        {
            fullPath = null;
            if(fileName.IsNullOrWhiteSpace()) return false;

            string expanded = Environment.ExpandEnvironmentVariables(fileName);
            foreach(string name in new[] { expanded, $"{expanded}.exe" })
            {
                if(Path.IsPathFullyQualified(name))
                {
                    if(File.Exists(name)) { fullPath = name; return true; }
                    continue;
                }

                if(name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) continue;
                foreach(string dir in new[] { Environment.SystemDirectory, Environment.GetFolderPath(Environment.SpecialFolder.Windows) })
                {
                    string candidate = Path.Combine(dir, name);
                    if(File.Exists(candidate)) { fullPath = candidate; return true; }
                }

                if(Registry.GetValue($@"{RegAppPath}\{name}", "", null) is string registered &&
                    Path.IsPathFullyQualified(registered) && File.Exists(registered))
                {
                    fullPath = registered;
                    return true;
                }
            }
            return false;
        }


        public static readonly ConcurrentDictionary<string, string> FilePathDic = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>从包含现有文件路径的命令语句中提取文件路径</summary>
        /// <param name="command">命令语句</param>
        /// <returns>成功提取返回现有文件路径，否则返回值为null</returns>
        public static string ExtractFilePath(string command)
        {
            if(command.IsNullOrWhiteSpace()) return null;
            if(FilePathDic.TryGetValue(command, out string cached)) return cached;
            else
            {
                string filePath = null;
                string partCmd = Environment.ExpandEnvironmentVariables(command);
                if(CommandTemplate.TrySplit(partCmd, out string executable, out string encoded) &&
                    string.Equals(Path.GetFileName(executable), ShellCommand.LauncherFileName, StringComparison.OrdinalIgnoreCase) &&
                    ShellCommand.TryDecodeTemplate(encoded, out ShellCommand shellCommand))
                {
                    GetFullFilePath(shellCommand.FileName, out filePath);
                    FilePathDic.TryAdd(command, filePath);
                    return filePath;
                }
                if(partCmd.StartsWith(ShellExecuteCommand, StringComparison.OrdinalIgnoreCase))
                {
                    partCmd = partCmd.Substring(ShellExecuteCommand.Length);
                    string[] arr = partCmd.Split(new[] { "\",\"" }, StringSplitOptions.None);
                    if(arr.Length > 0)
                    {
                        string fileName = arr[0];
                        if(GetFullFilePath(fileName, out filePath))
                        {
                            FilePathDic.TryAdd(command, filePath);
                            return filePath;
                        }
                        if(arr.Length > 1)
                        {
                            string arguments = arr[1];
                            filePath = ExtractFilePath(arguments);
                            if(filePath != null) return filePath;
                        }
                    }
                }

                string[] strs = Array.FindAll(partCmd.Split(IllegalChars), str
                    => !IgnoreCommandParts.Contains(str.Trim(), StringComparer.OrdinalIgnoreCase)).Reverse().ToArray();

                foreach(string str1 in strs)
                {
                    string str2 = str1;
                    int index = -1;
                    do
                    {
                        List<string> paths = new List<string>();
                        string path1 = str2.Substring(index + 1);
                        paths.Add(path1);
                        if(index > 0)
                        {
                            string path2 = str2.Substring(0, index);
                            paths.Add(path2);
                        }
                        int count = paths.Count;
                        for(int i = 0; i < count; i++)
                        {
                            foreach(char c in new[] { ',', '-' })
                            {
                                if(paths[i].Contains(c)) paths.AddRange(paths[i].Split(c));
                            }
                        }
                        foreach(string path in paths)
                        {
                            if(GetFullFilePath(path, out filePath))
                            {
                                FilePathDic.TryAdd(command, filePath);
                                return filePath;
                            }
                        }
                        str2 = path1;
                        index = str2.IndexOf(' ');
                    }
                    while(index != -1);
                }
                FilePathDic.TryAdd(command, null);
                return null;
            }
        }

        /// <summary>移除文件或文件夹名称中的非法字符</summary>
        /// <param name="fileName">文件或文件夹名称</param>
        /// <returns>返回移除非法字符后的文件或文件夹名称</returns>
        public static string RemoveIllegalChars(string fileName)
        {
            Array.ForEach(IllegalChars, c => fileName = fileName.Replace(c.ToString(), ""));
            return fileName.Replace("\\", "").Replace(":", "");
        }

        /// <summary>判断文件或文件夹或注册表项是否存在</summary>
        /// <param name="path">文件或文件夹或注册表项路径</param>
        /// <param name="type">路径类型</param>
        /// <returns>目标路径存在返回true，否则返回false</returns>
        public static bool ObjectPathExist(string path, PathType type)
        {
            switch(type)
            {
                case PathType.File:
                    return File.Exists(path);
                case PathType.Directory:
                    return Directory.Exists(path);
                case PathType.Registry:
                    using(var key = RegistryEx.GetRegistryKey(path)) return key != null;
                default:
                    return false;
            }
        }

        /// <summary>获取带序号的新路径</summary>
        /// <param name="oldPath">目标路径</param>
        /// <param name="type">路径类型</param>
        /// <returns>如果目标路径不存在则返回目标路径，否则返回带序号的新路径</returns>
        public static string GetNewPathWithIndex(string oldPath, PathType type, int startIndex = -1)
        {
            string newPath;
            string dirPath = type == PathType.Registry ? RegistryEx.GetParentPath(oldPath) : Path.GetDirectoryName(oldPath);
            string name = type == PathType.Registry ? RegistryEx.GetKeyName(oldPath) : Path.GetFileNameWithoutExtension(oldPath);
            string extension = type == PathType.Registry ? "" : Path.GetExtension(oldPath);

            do
            {
                newPath = $@"{dirPath}\{name}";
                if(startIndex > -1) newPath += startIndex;
                newPath += extension;
                startIndex++;
            } while(ObjectPathExist(newPath, type));
            return newPath;
        }
    }
}
