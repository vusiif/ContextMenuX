using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace ContextMenuX.Methods
{
    sealed class IniFileStorage
    {
        internal static readonly object WriteGate = new object();

        private const FileAttributes BasicAttributes = FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System
            | FileAttributes.Archive | FileAttributes.Normal | FileAttributes.Temporary | FileAttributes.Offline
            | FileAttributes.NotContentIndexed;

        private readonly string path;
        private readonly byte[] original;
        private readonly FileAttributes attributes;
        private readonly Encoding encoding;
        private readonly int preambleLength;
        private readonly bool encodedPreamble;
        private readonly string text;

        private IniFileStorage(string path, byte[] original, FileAttributes attributes)
        {
            this.path = path;
            this.original = original;
            this.attributes = attributes & BasicAttributes;
            encoding = original == null ? Encoding.Unicode : EncodingType.GetType(original);
            ReadOnlySpan<byte> preamble = encoding.Preamble;
            preambleLength = original == null || original.AsSpan().StartsWith(preamble) ? preamble.Length : 0;
            text = original == null ? string.Empty : encoding.GetString(original.AsSpan(preambleLength));
            // Some legacy encodings expose the BOM as a decoded character, rather than a byte preamble.
            encodedPreamble = preambleLength == 0 && text.StartsWith('\uFEFF');
            if(encodedPreamble) text = text.Substring(1);
        }

        internal static IniFileStorage Read(string path)
        {
            try
            {
                FileAttributes attributes = File.GetAttributes(path);
                if((attributes & FileAttributes.Directory) != 0) throw new IOException("INI path refers to a directory.");
                return new IniFileStorage(path, File.ReadAllBytes(path), attributes);
            }
            catch(Exception error) when(error is FileNotFoundException or DirectoryNotFoundException)
            {
                return new IniFileStorage(path, null, FileAttributes.Normal);
            }
        }

        internal List<string> ReadLines()
        {
            var lines = new List<string>();
            using var reader = new StringReader(text);
            while(reader.ReadLine() is string line) lines.Add(line);
            return lines;
        }

        internal void Save(List<string> lines)
        {
            int firstEnd = text.AsSpan().IndexOfAny('\r', '\n');
            string newLine = firstEnd < 0 ? Environment.NewLine
                : text[firstEnd] == '\n' ? "\n"
                : firstEnd + 1 < text.Length && text[firstEnd + 1] == '\n' ? "\r\n" : "\r";
            string updated = string.Join(newLine, lines);
            if(lines.Count > 0 && (original == null || text.Length == 0 || text.EndsWith('\r') || text.EndsWith('\n')))
                updated += newLine;
            if(original != null && updated == text) return;

            var outputEncoding = (Encoding)encoding.Clone();
            outputEncoding.EncoderFallback = EncoderFallback.ExceptionFallback;
            if(original != null && !outputEncoding.GetBytes(encodedPreamble ? "\uFEFF" + text : text).AsSpan().SequenceEqual(original.AsSpan(preambleLength)))
                throw new InvalidDataException("INI contents cannot be decoded and saved without data loss.");
            byte[] content = outputEncoding.GetBytes(encodedPreamble ? "\uFEFF" + updated : updated);
            string directory = Path.GetDirectoryName(path);
            FileOperations.CheckSafePath(path);
            Directory.CreateDirectory(directory);
            string temporary = Path.Combine(directory, ".contextmenux-" + Guid.NewGuid().ToString("N") + ".tmp");
            bool ownsTemporary = false;
            try
            {
                using(var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    ownsTemporary = true;
                    stream.Write(encoding.Preamble.Slice(0, preambleLength));
                    stream.Write(content);
                    stream.Flush(true);
                }

                if(original == null)
                {
                    FileOperations.CheckSafePath(path);
                    if(Path.GetFileName(path).Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
                        File.SetAttributes(temporary, FileAttributes.Hidden | FileAttributes.System);
                    File.Move(temporary, path);
                }
                else Replace(temporary);
                ownsTemporary = false;
            }
            finally
            {
                if(ownsTemporary) DeleteTemporary(temporary);
            }
        }

        internal void Delete()
        {
            if(original == null) return;
            VerifyOriginal();
            bool readOnly = (attributes & FileAttributes.ReadOnly) != 0;
            if(readOnly) SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
            try { File.Delete(path); }
            catch
            {
                if(readOnly) SetAttributes(path, attributes);
                throw;
            }
        }

        private void Replace(string temporary)
        {
            VerifyOriginal();
            string backup = temporary + ".bak";
            bool readOnly = (attributes & FileAttributes.ReadOnly) != 0;
            bool installed = false;
            if(readOnly) SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
            try
            {
                File.Replace(temporary, path, backup);
                installed = true;
                SetAttributes(path, attributes);
            }
            catch(Exception error)
            {
                try
                {
                    if(installed || File.Exists(backup))
                    {
                        if(!installed && File.Exists(path))
                            throw new IOException("The destination name is occupied after replacement failed.");
                        File.Move(backup, path, installed);
                    }
                    if(readOnly) SetAttributes(path, attributes);
                }
                catch(Exception recoveryError)
                {
                    throw new IOException($"INI replacement failed and automatic recovery was incomplete. Recovery path: {backup}",
                        new AggregateException(error, recoveryError));
                }
                throw;
            }
            DeleteTemporary(backup);
        }

        private void VerifyOriginal()
        {
            FileOperations.CheckSafePath(path);
            FileAttributes currentAttributes = File.GetAttributes(path);
            if((currentAttributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Atomic INI edits require a regular file rather than a reparse point.");
            if((currentAttributes & BasicAttributes) != attributes || !File.ReadAllBytes(path).AsSpan().SequenceEqual(original))
                throw new IOException("The INI file changed while the edit was being prepared.");
        }

        private static void SetAttributes(string path, FileAttributes value) =>
            File.SetAttributes(path, value == 0 ? FileAttributes.Normal : value);

        private static void DeleteTemporary(string path)
        {
            try { File.Delete(path); }
            catch(Exception error) when(error is IOException or UnauthorizedAccessException)
            {
                Trace.WriteLine(error);
            }
        }
    }
}
