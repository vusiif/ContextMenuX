using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using System.Text;
using System.Text.Json;
using ContextMenuX.Methods;

namespace ContextMenuX.Controls
{
    internal static class UAWebClient
    {
        private static readonly HttpClient Client = CreateClient();
        private static readonly object LanguageWriteGate = new object();
        private const int MaxDownloadBytes = 2 * 1024 * 1024;
        private const int MaxInstalledBytes = 4 * MaxDownloadBytes + 2;

        internal sealed record LanguageSource(string Name, string BlobId, int? Size);

        private static HttpClient CreateClient()
        {
            var client = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(20),
                MaxResponseContentBufferSize = MaxDownloadBytes
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("ContextMenuX");
            return client;
        }

        internal static async Task<bool> DownloadLanguageAsync(string filePath, string catalogUrl, string rawDirectory,
            LanguageSource source, HttpClient client = null)
        {
            client ??= Client;
            try
            {
                var before = ReadInstalledLanguage(filePath);
                string name = Uri.EscapeDataString(source.Name);
                int? expectedSize = source.Size;
                if(!expectedSize.HasValue)
                {
                    // The directory endpoint may omit size. Require matching metadata from the file endpoint.
                    using var detail = await ReadJsonAsync(client, $"{catalogUrl.TrimEnd('/')}/{name}").ConfigureAwait(false);
                    var data = detail.RootElement;
                    if(ReadString(data, "name") != source.Name || ReadString(data, "type") != "file"
                        || !source.BlobId.Equals(ReadString(data, "sha"), StringComparison.OrdinalIgnoreCase))
                        return false;
                    expectedSize = ReadSize(data);
                }
                if(expectedSize is not (> 0 and <= MaxDownloadBytes)) return false;
                byte[] bytes = await client.GetByteArrayAsync($"{rawDirectory.TrimEnd('/')}/{name}").ConfigureAwait(false);
                return bytes.Length == expectedSize && RepositoryBlob.Matches(bytes, source.BlobId)
                    && SaveLanguage(filePath, bytes, before);
            }
            catch(Exception error) when(error is HttpRequestException or OperationCanceledException or JsonException
                or IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
            {
                Trace.WriteLine(error);
                return false;
            }
        }

        private sealed record InstalledLanguage(byte[] Content, FileAttributes Attributes, DateTime Modified);

        private static InstalledLanguage ReadInstalledLanguage(string path)
        {
            FileOperations.CheckSafePath(path);
            try
            {
                var info = new FileInfo(path);
                return new InstalledLanguage(SnapshotFile.ReadBounded(path, MaxInstalledBytes), info.Attributes, info.LastWriteTimeUtc);
            }
            catch(FileNotFoundException) { return null; }
        }

        private static bool SameLanguage(InstalledLanguage before, InstalledLanguage current)
        {
            if(before == null || current == null) return before == current;
            return before.Modified == current.Modified && before.Attributes == current.Attributes
                && before.Content.AsSpan().SequenceEqual(current.Content);
        }

        private static bool SaveLanguage(string filePath, byte[] bytes, InstalledLanguage before)
        {
            // Bundled languages include both UTF-8 and BOM-prefixed UTF-16.
            Encoding encoding = bytes.AsSpan().StartsWith(Encoding.Unicode.Preamble) ? new UnicodeEncoding(false, true, true)
                : bytes.AsSpan().StartsWith(Encoding.BigEndianUnicode.Preamble) ? new UnicodeEncoding(true, true, true)
                : new UTF8Encoding(false, true);
            string contents;
            try { contents = encoding.GetString(bytes).TrimStart('\uFEFF').ReplaceLineEndings(Environment.NewLine); }
            catch(DecoderFallbackException) { return false; }
            if(string.IsNullOrWhiteSpace(contents)) return false;
            var language = new ContextMenuX.Methods.IniReader(new StringBuilder(contents));
            if(string.IsNullOrWhiteSpace(language.GetValue("General", "Language"))) return false;

            string temp = null;
            bool ownsTemp = false;
            try
            {
                FileOperations.CheckSafePath(filePath);
                temp = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(filePath)), Guid.NewGuid().ToString("N") + ".tmp");
                FileOperations.CheckSafePath(temp);
                using(var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    ownsTemp = true;
                    using var writer = new StreamWriter(stream, Encoding.Unicode);
                    writer.Write(contents);
                }
                lock(LanguageWriteGate)
                {
                    if(!SameLanguage(before, ReadInstalledLanguage(filePath))) return false;
                    FileOperations.CheckSafePath(temp);
                    if(before == null) File.Move(temp, filePath);
                    else if(!before.Content.AsSpan().SequenceEqual(File.ReadAllBytes(temp)))
                        // The installed copy may hold local wording. Keep it in the file history before replacing it.
                        GuardedFiles.Run("Language.Update", new[] { filePath }, () =>
                        {
                            if(!SameLanguage(before, ReadInstalledLanguage(filePath)))
                                throw new IOException("语言文件在备份期间已变化，未覆盖。");
                            File.Move(temp, filePath, true);
                        });
                    else return true;
                    ownsTemp = false;
                }
                return true;
            }
            catch(Exception exception) when(exception is IOException || exception is UnauthorizedAccessException)
            {
                Trace.WriteLine(exception);
                return false;
            }
            finally
            {
                if(ownsTemp)
                {
                    try { FileOperations.CheckSafePath(temp); File.Delete(temp); }
                    catch(Exception exception) when(exception is IOException || exception is UnauthorizedAccessException)
                    {
                        Trace.WriteLine(exception);
                    }
                }
            }
        }

        internal static async Task<Dictionary<string, LanguageSource>> GetLanguageSourcesAsync(string url, HttpClient client = null)
        {
            try
            {
                using var document = await ReadJsonAsync(client ?? Client, url).ConfigureAwait(false);
                return LanguageSources(document.RootElement);
            }
            catch(Exception error) when(error is HttpRequestException or OperationCanceledException or JsonException)
            {
                Trace.WriteLine(error);
                return new(StringComparer.OrdinalIgnoreCase);
            }
        }

        private static async Task<JsonDocument> ReadJsonAsync(HttpClient client, string url) =>
            JsonDocument.Parse(await client.GetByteArrayAsync(url).ConfigureAwait(false));

        private static Dictionary<string, LanguageSource> LanguageSources(JsonElement catalog)
        {
            var sources = new Dictionary<string, LanguageSource>(StringComparer.OrdinalIgnoreCase);
            if(catalog.ValueKind != JsonValueKind.Array) return sources;
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            LanguageSource legacyArabic = null;
            bool seenLegacy = false;
            foreach(var entry in catalog.EnumerateArray())
            {
                string name = ReadString(entry, "name");
                if(ReadString(entry, "type") != "file" || string.IsNullOrWhiteSpace(name)
                    || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) continue;
                bool legacy = name == "ar-DZ عربية";
                if(!legacy && !string.Equals(Path.GetExtension(name), ".ini", StringComparison.OrdinalIgnoreCase)) continue;
                string language = legacy ? "ar-DZ" : Path.GetFileNameWithoutExtension(name);
                if(string.IsNullOrWhiteSpace(language) || language.Trim() != language) continue;
                string id = ReadString(entry, "sha");
                int? size = ReadSize(entry);
                bool missingSize = !entry.TryGetProperty("size", out var field) || field.ValueKind == JsonValueKind.Null;
                var source = RepositoryBlob.IsValidId(id) && (size.HasValue || missingSize)
                    ? new LanguageSource(name, id, size) : null;
                if(legacy)
                {
                    legacyArabic = seenLegacy ? null : source;
                    seenLegacy = true;
                }
                else if(!names.Add(language)) sources.Remove(language);
                else if(source != null) sources.Add(language, source);
            }
            if(legacyArabic != null && !names.Contains("ar-DZ")) sources.Add("ar-DZ", legacyArabic);
            return sources;
        }

        private static string ReadString(JsonElement element, string name) =>
            element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value)
                && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

        private static int? ReadSize(JsonElement entry) =>
            entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty("size", out var value)
                && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int size)
                && size is > 0 and <= MaxDownloadBytes ? size : null;
    }
}
