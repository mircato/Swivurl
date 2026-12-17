using System.Text;
using System.Text.Json;
using Swivurl.Core.Diagnostics;
using Swivurl.Core.Models;

namespace Swivurl.Core.Storage;

/// <summary>
/// Append-only JSON Lines file. Appending one line is cheap and safe to do from the launcher and the app
/// at the same time, unlike rewriting the whole settings file on every click as the old app did.
/// </summary>
public sealed class HistoryStore(string path)
{
    public static HistoryStore Default => new(AppPaths.HistoryFile);

    public string FilePath { get; } = path;

    public void Append(HistoryEntry entry, int maxEntries)
    {
        byte[] line = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(entry, SwivurlCompactJsonContext.Default.HistoryEntry) + "\n");
        try
        {
            using var _ = Lock();
            long length = AtomicFile.RetryOnSharingViolation(() =>
            {
                using var fs = OpenForAppend();
                fs.Write(line);
                return fs.Length;
            });

            // Compact rarely: once the file holds about twice the allowed entries. Lines are counted only
            // when the size suggests it, judged by this line's length, so most clicks never read the file.
            if (maxEntries > 0 && length > (long)maxEntries * 3 / 2 * line.Length && CountLines() > maxEntries * 2)
                Trim(maxEntries);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not write history: {ex.Message}");
        }
    }

    /// <summary>
    /// Adds entries (oldest first) that are not in the history yet, same link at the same time, in one
    /// write. For imports: running the same import twice adds nothing the second time. Returns how many were added.
    /// </summary>
    public int AppendNew(IReadOnlyList<HistoryEntry> entries, int maxEntries)
    {
        if (entries.Count == 0)
            return 0;
        var known = Read().Select(e => (e.Url, e.Time)).ToHashSet();
        var sb = new StringBuilder();
        int added = 0;
        foreach (var e in entries)
        {
            if (!known.Add((e.Url, e.Time)))
                continue;
            sb.Append(JsonSerializer.Serialize(e, SwivurlCompactJsonContext.Default.HistoryEntry)).Append('\n');
            added++;
        }
        if (added == 0)
            return 0;
        try
        {
            using var _ = Lock();
            AtomicFile.RetryOnSharingViolation(() =>
            {
                using var fs = OpenForAppend();
                fs.Write(Encoding.UTF8.GetBytes(sb.ToString()));
            });
            if (maxEntries > 0 && CountLines() > maxEntries)
                Trim(maxEntries);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not write history: {ex.Message}");
            return 0;
        }
        return added;
    }

    private FileStream OpenForAppend()
    {
        try
        {
            return new FileStream(FilePath, FileMode.Append, FileAccess.Write, FileShare.Read | FileShare.Delete);
        }
        catch (DirectoryNotFoundException)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            return new FileStream(FilePath, FileMode.Append, FileAccess.Write, FileShare.Read | FileShare.Delete);
        }
    }

    /// <summary>
    /// The launcher and the app both write. Compacting rewrites the file, so without this a link recorded
    /// between reading and replacing it would be lost.
    /// </summary>
    private IDisposable Lock()
    {
        string name = @"Local\Swivurl.History." + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(FilePath.ToLowerInvariant())), 0, 8);
        var mutex = new Mutex(false, name);
        try
        {
            if (!mutex.WaitOne(TimeSpan.FromSeconds(2)))
                throw new IOException("history is busy");
        }
        catch (AbandonedMutexException) { } // the other writer crashed while holding it: we own it now
        catch
        {
            mutex.Dispose();
            throw;
        }
        return new Releaser(mutex);
    }

    private sealed class Releaser(Mutex mutex) : IDisposable
    {
        public void Dispose()
        {
            mutex.ReleaseMutex();
            mutex.Dispose();
        }
    }

    /// <summary>Newest first. Reads from the end of the file, so asking for a few entries stays fast.</summary>
    public List<HistoryEntry> Read(int max = int.MaxValue)
    {
        var result = new List<HistoryEntry>();
        if (max <= 0 || !File.Exists(FilePath))
            return result;

        List<string> lines;
        try
        {
            lines = AtomicFile.RetryOnSharingViolation(() => ReadLastLines(FilePath, max));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not read history: {ex.Message}");
            return result;
        }

        foreach (var line in lines)
        {
            try
            {
                if (JsonSerializer.Deserialize(line, SwivurlCompactJsonContext.Default.HistoryEntry) is { } entry)
                    result.Add(entry);
            }
            catch (JsonException)
            {
                // A torn last line after a crash: skip it rather than losing the whole history.
            }
        }
        return result;
    }

    /// <summary>False when the file could not be deleted (the caller tells the user).</summary>
    public bool Clear()
    {
        try
        {
            using var _ = Lock();
            AtomicFile.RetryOnSharingViolation(() => File.Delete(FilePath));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not clear history: {ex.Message}");
            return false;
        }
    }

    /// <summary>Called with the lock held.</summary>
    private void Trim(int maxEntries)
    {
        var keep = Read(maxEntries);
        keep.Reverse();
        var sb = new StringBuilder();
        foreach (var e in keep)
            sb.Append(JsonSerializer.Serialize(e, SwivurlCompactJsonContext.Default.HistoryEntry)).Append('\n');
        AtomicFile.WriteAllText(FilePath, sb.ToString());
    }

    private int CountLines()
    {
        using var fs = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        int count = 0;
        Span<byte> buffer = stackalloc byte[8192];
        int n;
        while ((n = fs.Read(buffer)) > 0)
            count += buffer[..n].Count((byte)'\n');
        return count;
    }

    /// <summary>Up to <paramref name="max"/> non-empty lines, newest (last) first, read backwards in blocks.</summary>
    private static List<string> ReadLastLines(string path, int max)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var lines = new List<string>();
        var pending = new List<byte>(); // bytes of the line being assembled, in reverse order
        var block = new byte[64 * 1024];
        long position = fs.Length;

        void Flush()
        {
            if (pending.Count == 0)
                return;
            pending.Reverse();
            string line = Encoding.UTF8.GetString(pending.ToArray()).Trim();
            pending.Clear();
            if (line.Length > 0)
                lines.Add(line);
        }

        while (position > 0 && lines.Count < max)
        {
            int size = (int)Math.Min(block.Length, position);
            position -= size;
            fs.Position = position;
            fs.ReadExactly(block, 0, size);
            for (int i = size - 1; i >= 0 && lines.Count < max; i--)
            {
                if (block[i] == (byte)'\n')
                    Flush();
                else
                    pending.Add(block[i]);
            }
        }
        if (lines.Count < max)
            Flush();
        return lines;
    }
}
