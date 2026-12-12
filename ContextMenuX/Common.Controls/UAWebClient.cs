using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;

namespace ContextMenuX.Controls
{
    internal static class UAWebClient
    {
        private static readonly HttpClient Client = CreateClient();

        private static HttpClient CreateClient()
        {
            var client = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(20),
                MaxResponseContentBufferSize = 2 * 1024 * 1024
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("ContextMenuX");
            return client;
        }

        internal static async Task<bool> DownloadLanguageAsync(string filePath, string fileUrl)
        {
            try
            {
                byte[] bytes = await Client.GetByteArrayAsync(fileUrl).ConfigureAwait(false);
                return SaveLanguage(filePath, bytes);
            }
            catch(Exception error) when(error is HttpRequestException or OperationCanceledException)
            {
                Trace.WriteLine(error);
                return false;
            }
        }

        internal static bool SaveLanguage(string filePath, byte[] bytes)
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
                temp = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(filePath)), Guid.NewGuid().ToString("N") + ".tmp");
                using(var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    ownsTemp = true;
                    using var writer = new StreamWriter(stream, Encoding.Unicode);
                    writer.Write(contents);
                }
                File.Move(temp, filePath, true);
                ownsTemp = false;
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
                    try { File.Delete(temp); }
                    catch(Exception exception) when(exception is IOException || exception is UnauthorizedAccessException)
                    {
                        Trace.WriteLine(exception);
                    }
                }
            }
        }

        internal static Dictionary<string, string> LanguageSources(XmlDocument catalog)
        {
            var sources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if(catalog?.DocumentElement == null) return sources;
            foreach(XmlNode entry in catalog.DocumentElement.ChildNodes)
            {
                string name = entry.SelectSingleNode("name")?.InnerText;
                if(entry.SelectSingleNode("type")?.InnerText != "file" || string.IsNullOrEmpty(name)) continue;
                // Only this bundled legacy filename is allowed without the .ini extension.
                if(name == "ar-DZ عربية")
                {
                    sources.TryAdd("ar-DZ", name);
                    continue;
                }
                if(name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                    !string.Equals(Path.GetExtension(name), ".ini", StringComparison.OrdinalIgnoreCase)) continue;
                string language = Path.GetFileNameWithoutExtension(name);
                if(!string.IsNullOrWhiteSpace(language)) sources[language] = name;
            }
            return sources;
        }

        /// <summary>获取网页Json文本并加工为Xml</summary>
        internal static async Task<XmlDocument> GetWebJsonToXmlAsync(string url)
        {
            try
            {
                byte[] bytes = await Client.GetByteArrayAsync(url).ConfigureAwait(false);
                using(XmlReader xReader = JsonReaderWriterFactory.CreateJsonReader(bytes, new XmlDictionaryReaderQuotas()))
                {
                    XmlDocument doc = new XmlDocument();
                    doc.Load(xReader);
                    return doc;
                }
            }
            catch(Exception error) when(error is HttpRequestException or OperationCanceledException or XmlException)
            {
                Trace.WriteLine(error);
                return null;
            }
        }
    }
}
