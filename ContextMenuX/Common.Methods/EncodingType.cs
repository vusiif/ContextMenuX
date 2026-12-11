using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Unicode;

namespace ContextMenuX.Methods
{
    /* 获取文本文件编码类型
     * 代码参考：https://www.cnblogs.com/guyun/p/4262587.html (Napoléon)*/
    public static class EncodingType
    {
        /// <summary>各种带BOM的编码BOM值</summary>
        private static readonly Dictionary<byte[], Encoding> EncodingBomBytes = new Dictionary<byte[], Encoding>
        {
            { new byte[] { 0xEF, 0xBB, 0xBF }, Encoding.UTF8 },                         //UTF-8         EF BB BF
            { new byte[] { 0xFF, 0xFE, 0x00, 0x00 }, Encoding.UTF32 },                  //UTF-32LE      FF FE 00 00
            { new byte[] { 0xFF, 0xFE }, Encoding.Unicode },                            //UTF-16LE      FF FE
            { new byte[] { 0xFE, 0xFF }, Encoding.BigEndianUnicode },                   //UTF-16BE      FE FF
            { new byte[] { 0x2B, 0x2F, 0x76 }, Encoding.UTF7 },                         //UTF-7         2B 2F 76
            { new byte[] { 0x00, 0x00, 0xFE, 0xFF }, new UTF32Encoding(true, true) },   //UTF-32BE      00 00 FE FF
        };

        /// <summary>获取给定的文件的编码类型</summary> 
        /// <param name=“filePath“>文件路径</param> 
        /// <returns>文件的编码类型</returns> 
        public static Encoding GetType(string filePath)
        {
            return GetType(File.ReadAllBytes(filePath));
        }

        internal static Encoding GetType(byte[] bytes)
        {
            foreach(var kv in EncodingBomBytes)
            {
                if(bytes.Length < kv.Key.Length) continue;
                int i = -1;
                bool flag = kv.Key.All(s => { i++; return s == bytes[i]; });
                if(flag) return kv.Value;
            }
            if(Utf8.IsValid(bytes)) return Encoding.UTF8;
            // Preserve the Windows ANSI fallback used by .NET Framework; modern Encoding.Default is UTF-8.
            return CodePagesEncodingProvider.Instance.GetEncoding(0) ?? Encoding.Default;
        }
    }
}
