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
        string line = JsonSerializer.Serialize(entry, SwivurlCompactJsonContext.Default.HistoryEntry) + "\n";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            AtomicFile.RetryOnSharingViolation(() =>
            {
                using var fs = new FileStream(FilePath, FileMode.Append, FileAccess.Write, FileShare.Read);
                fs.Write(Encoding.UTF8.GetBytes(line));
            });

            // Compact rarely: only once the file holds twice the allowed entries. The size check
            // (no line is shorter than MinLineBytes) avoids counting lines on every click.
            if (maxEntries > 0 && new FileInfo(FilePath).Length > (long)maxEntries * 2 * MinLineBytes &&
                CountLines() > maxEntries * 2)
                Trim(maxEntries);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not write history: {ex.Message}");
        }
    }

    /// <summary>Newest first.</summary>
    public List<HistoryEntry> Read(int max = int.MaxValue)
    {
        var result = new List<HistoryEntry>();
        if (!File.Exists(FilePath))
            return result;

        string[] lines;
        try
        {
            lines = AtomicFile.RetryOnSharingViolation(() => ReadLinesShared(FilePath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not read history: {ex.Message}");
            return result;
        }

        for (int i = lines.Length - 1; i >= 0 && result.Count < max; i--)
        {
            if (string.IsNullOrWhiteSpace(lines[i]))
                continue;
            try
            {
                if (JsonSerializer.Deserialize(lines[i], SwivurlCompactJsonContext.Default.HistoryEntry) is { } entry)
                    result.Add(entry);
            }
            catch (JsonException)
            {
                // A torn last line after a crash: skip it rather than losing the whole history.
            }
        }
        return result;
    }

    public void Clear()
    {
        try { AtomicFile.RetryOnSharingViolation(() => File.Delete(FilePath)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Warn($"Could not clear history: {ex.Message}"); }
    }

    private void Trim(int maxEntries)
    {
        var keep = Read(maxEntries);
        keep.Reverse();
        var sb = new StringBuilder();
        foreach (var e in keep)
            sb.Append(JsonSerializer.Serialize(e, SwivurlCompactJsonContext.Default.HistoryEntry)).Append('\n');
        AtomicFile.WriteAllText(FilePath, sb.ToString());
    }

    private const int MinLineBytes = 40;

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

    private static string[] ReadLinesShared(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(fs, Encoding.UTF8);
        return reader.ReadToEnd().Split('\n');
    }
}
