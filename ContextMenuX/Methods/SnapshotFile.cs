using System;
using System.IO;
using System.Threading;

namespace ContextMenuX.Methods
{
    internal static class SnapshotFile
    {
        internal static byte[] ReadBounded(string path, int maxBytes)
        {
            if(!Path.IsPathFullyQualified(path)) path = Path.GetFullPath(path);
            FileOperations.CheckSafePath(path);
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            long length = stream.Length;
            if(length > maxBytes) throw new InvalidDataException("快照或校验文件超过读取上限。");
            byte[] data = new byte[(int)length];
            stream.ReadExactly(data);
            if(stream.ReadByte() != -1) throw new IOException("快照在读取期间发生变化。");
            return data;
        }

        internal static string ReadText(string path, int maxBytes)
        {
            using var reader = new StreamReader(new MemoryStream(ReadBounded(path, maxBytes)));
            return reader.ReadToEnd();
        }

        // Only retry the atomic replacement of a state record, never the recorded operation.
        internal static void ReplaceState(string temp, string destination)
        {
            const int accessDenied = unchecked((int)0x80070005);
            const int sharingViolation = unchecked((int)0x80070020);
            const int lockViolation = unchecked((int)0x80070021);
            const int maxAttempts = 4;
            for(int attempt = 1; ; attempt++)
            {
                try
                {
                    FileOperations.CheckSafePath(temp);
                    FileOperations.CheckSafePath(destination);
                    File.Move(temp, destination, true);
                    return;
                }
                catch(Exception exception) when(attempt < maxAttempts &&
                    exception.HResult is accessDenied or sharingViolation or lockViolation)
                {
                    // Access denied can also occur briefly while another handle is closing.
                    Thread.Sleep(25 * attempt);
                }
            }
        }
    }
}
