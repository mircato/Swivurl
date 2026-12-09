using System.Text;
using Swivurl.Core.Storage;

namespace Swivurl.Core.Diagnostics;

/// <summary>
/// Tiny file logger, deliberately dependency-free so the AOT launcher starts fast.
/// Replaces the silent catch-all blocks of the old app: failures are now written to
/// %LOCALAPPDATA%\Swivurl\logs\swivurl.log.
/// </summary>
public static class Log
{
    private const long MaxBytes = 1024 * 1024;
    private static readonly Lock Gate = new();

    /// <summary>Set once at startup ("launcher" or "app") so mixed log lines can be told apart.</summary>
    public static string Component { get; set; } = "core";

    public static void Info(string message) => Write("INFO", message, null);
    public static void Warn(string message) => Write("WARN", message, null);
    public static void Error(string message, Exception? ex = null) => Write("ERROR", message, ex);

    private static void Write(string level, string message, Exception? ex)
    {
        try
        {
            var line = new StringBuilder()
                .Append(DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz"))
                .Append(' ').Append(level)
                .Append(" [").Append(Component).Append(':').Append(Environment.ProcessId).Append("] ")
                .Append(message);
            if (ex is not null)
            {
                line.Append(" | ").Append(ex.GetType().Name).Append(": ").Append(ex.Message);
                for (var inner = ex.InnerException; inner is not null; inner = inner.InnerException)
                    line.Append(" → ").Append(inner.GetType().Name).Append(": ").Append(inner.Message);
            }
            line.Append(Environment.NewLine);

            lock (Gate)
            {
                Directory.CreateDirectory(AppPaths.LogDir);
                string file = Path.Combine(AppPaths.LogDir, "swivurl.log");
                var info = new FileInfo(file);
                if (info.Exists && info.Length > MaxBytes)
                    File.Move(file, Path.Combine(AppPaths.LogDir, "swivurl.old.log"), overwrite: true);

                using var fs = new FileStream(file, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                fs.Write(Encoding.UTF8.GetBytes(line.ToString()));
            }
        }
        catch
        {
            // Logging must never take the app down.
        }
    }
}
