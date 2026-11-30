using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace LocalAIAgentClient
{
    internal static class ClientLog
    {
        private const int MaxBytes = 512 * 1024;
        private static readonly object Sync = new object();

        internal static void Write(string root, string operation, Exception error)
        {
            // Exception messages can include a sign-in URL, cookie header, or serialized account.
            // Keep the operation, error codes and throwing methods. The dialog shows the original message.
            lock (Sync) {
                try {
                    Directory.CreateDirectory(root);
                    var path = Path.Combine(root, "client.log");
                    if (File.Exists(path) && new FileInfo(path).Length >= MaxBytes) {
                        File.Copy(path, path + ".1", true);
                        File.Delete(path);
                    }
                    using (var log = File.AppendText(path)) {
                        log.WriteLine($"{DateTimeOffset.Now:O} {operation}");
                        for (var ex = error; ex != null; ex = ex.InnerException) {
                            log.WriteLine($"{ex.GetType().FullName} (0x{ex.HResult:X8})");
                            if (ex is Win32Exception native)
                                log.WriteLine($"Win32 {native.NativeErrorCode}: {new Win32Exception(native.NativeErrorCode).Message}");
                            log.WriteLine(new StackTrace(ex, false));
                        }
                    }
                } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) {
                    Trace.WriteLine(ex.GetType().Name + " writing client.log");
                }
            }
        }
    }
}
