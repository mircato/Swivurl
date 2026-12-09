namespace Swivurl.Core.Storage;

internal static class AtomicFile
{
    /// <summary>
    /// Writes to a temp file in the same folder, then swaps it in. A crash or power loss mid-write
    /// leaves either the old file or the new one, never a truncated mix. Readers never see a partial file.
    /// </summary>
    public static void WriteAllText(string path, string contents)
    {
        string dir = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(dir);
        string temp = Path.Combine(dir, $".{Path.GetFileName(path)}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp");

        try
        {
            using (var fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            using (var writer = new StreamWriter(fs, new System.Text.UTF8Encoding(false)))
            {
                writer.Write(contents);
            }

            RetryOnSharingViolation(() => File.Move(temp, path, overwrite: true));
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { }
        }
    }

    /// <summary>Another process (the launcher or the app) may hold the file for a few milliseconds.</summary>
    public static T RetryOnSharingViolation<T>(Func<T> action, int attempts = 8)
    {
        for (int i = 1; ; i++)
        {
            try { return action(); }
            catch (IOException) when (i < attempts) { Thread.Sleep(15 * i); }
            catch (UnauthorizedAccessException) when (i < attempts) { Thread.Sleep(15 * i); }
        }
    }

    public static void RetryOnSharingViolation(Action action, int attempts = 8) =>
        RetryOnSharingViolation<bool>(() => { action(); return true; }, attempts);
}
