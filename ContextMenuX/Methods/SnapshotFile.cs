using System;
using System.IO;
using System.Threading;

namespace ContextMenuX.Methods
{
    internal static class SnapshotFile
    {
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
