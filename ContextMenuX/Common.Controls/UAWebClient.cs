using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;

namespace ContextMenuX.Controls
{
    public sealed class UAWebClient : WebClient
    {
        public UAWebClient()
        {
            // Let Windows and .NET negotiate the supported TLS protocol.
            //网络传输默认文本编码 UTF-8
            this.Encoding = Encoding.UTF8;
            //远程服务器返回错误: (403) 已禁止
            //浏览器 F12 console 输入 console.log(navigator.userAgent); 获取 User Agent
            this.Headers.Add("User-Agent",
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) " +
                "Chrome/90.0.4430.212 Safari/537.36 Edg/90.0.818.66");
        }

        /// <summary>获取网页文本</summary>
        public string GetWebString(string url)
        {
            try
            {
                string str = this.DownloadString(url);
                str = str?.ReplaceLineEndings(Environment.NewLine);
                return str;
            }
            catch { return null; }
        }

        /// <summary>将网络文本写入本地文件</summary>
        /// <param name="filePath">本地文件路径</param>
        /// <param name="fileUrl">网络文件Raw路径</param>
        internal bool DownloadLanguage(string filePath, string fileUrl)
        {
            string contents = GetWebString(fileUrl);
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

        /// <summary>获取网页Json文本并加工为Xml</summary>
        public XmlDocument GetWebJsonToXml(string url)
        {
            try
            {
                byte[] bytes = this.DownloadData(url);
                using(XmlReader xReader = JsonReaderWriterFactory.CreateJsonReader(bytes, XmlDictionaryReaderQuotas.Max))
                {
                    XmlDocument doc = new XmlDocument();
                    doc.Load(xReader);
                    return doc;
                }
            }
            catch { return null; }
        }
    }
}
