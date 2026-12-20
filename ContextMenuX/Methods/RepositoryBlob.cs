using System;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace ContextMenuX.Methods
{
    internal static class RepositoryBlob
    {
        internal static bool IsValidId(string id) => id?.Length == 40 && id.All(Uri.IsHexDigit);

        internal static bool Matches(byte[] content, string expected)
        {
            // The contents APIs report Git blob IDs, which include the blob header.
            byte[] header = Encoding.ASCII.GetBytes("blob " + content.Length.ToString(CultureInfo.InvariantCulture) + "\0");
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
            hash.AppendData(header);
            hash.AppendData(content);
            return string.Equals(Convert.ToHexString(hash.GetHashAndReset()), expected, StringComparison.OrdinalIgnoreCase);
        }
    }
}
