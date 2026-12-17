using System.Security.Cryptography;
using System.Text;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Swivurl.Core.Diagnostics;
using Swivurl.Core.Storage;
using Windows.Storage;
using Windows.Storage.FileProperties;

namespace Swivurl.App.Services;

/// <summary>
/// Browser icons from their executables, loaded once per app session and kept on disk between sessions:
/// asking the shell takes tens of milliseconds per browser, reading the kept picture almost nothing, which
/// is what the first picker after Swivurl starts needs. Requests for the same file share one load:
/// several links arriving together used to start parallel thumbnail reads of the same exe, and the shell
/// rejected the overlapping ones.
/// </summary>
public static class IconCache
{
    private static readonly Dictionary<string, Task<ImageSource?>> Cache = new(StringComparer.OrdinalIgnoreCase);

    // The shell's thumbnail reader rejects some overlapping requests ("data not yet available"),
    // so icons load one at a time. Each takes a few milliseconds and the result is cached.
    private static readonly SemaphoreSlim Gate = new(1, 1);

    /// <summary>Call on the UI thread (BitmapImage is a UI object).</summary>
    public static Task<ImageSource?> GetAsync(string exePath)
    {
        if (!Cache.TryGetValue(exePath, out var task))
        {
            task = LoadAsync(exePath);
            Cache[exePath] = task;
        }
        return task;
    }

    private static async Task<ImageSource?> LoadAsync(string exePath)
    {
        await Gate.WaitAsync();
        try
        {
            return await LoadOnceAsync(exePath);
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>Loads the icons of these programs ahead of time, so the picker has them when it first opens.</summary>
    public static void Warm(IEnumerable<string> exePaths)
    {
        foreach (var path in exePaths.Where(p => !string.IsNullOrEmpty(p)).Distinct(StringComparer.OrdinalIgnoreCase))
            _ = GetAsync(path);
    }

    private static string Folder => Path.Combine(AppPaths.LocalDir, "icons");

    private static string Hash(string text) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];

    /// <summary>
    /// "&lt;path hash&gt;-&lt;version hash&gt;.img": the file's time and size are part of the name, so a browser
    /// that updated (and may have a new icon) is read from the shell again.
    /// </summary>
    private static (string File, string Prefix)? KeptFile(string exePath)
    {
        var info = new FileInfo(exePath);
        if (!info.Exists)
            return null;
        string prefix = Hash(exePath.ToUpperInvariant()) + "-";
        return (Path.Combine(Folder, prefix + Hash($"{info.LastWriteTimeUtc.Ticks}:{info.Length}") + ".img"), prefix);
    }

    private static async Task<ImageSource?> FromKeptAsync(string file)
    {
        if (!File.Exists(file))
            return null;
        try
        {
            byte[] bytes = await File.ReadAllBytesAsync(file);
            var image = new BitmapImage();
            await image.SetSourceAsync(new MemoryStream(bytes).AsRandomAccessStream());
            return image;
        }
        catch (Exception ex)
        {
            Log.Warn($"A kept icon could not be read, asking the shell: {ex.Message}");
            try { File.Delete(file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return null;
        }
    }

    private static void Keep(string file, string prefix, byte[] bytes)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            // Earlier pictures of the same program, from before it updated.
            foreach (var old in Directory.EnumerateFiles(Folder, prefix + "*.img"))
                if (!old.Equals(file, StringComparison.OrdinalIgnoreCase))
                    File.Delete(old);
            File.WriteAllBytes(file + ".tmp", bytes);
            File.Move(file + ".tmp", file, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not keep an icon: {ex.Message}");
        }
    }

    private static async Task<ImageSource?> LoadOnceAsync(string exePath)
    {
        var kept = KeptFile(exePath);
        if (kept is { } k && await FromKeptAsync(k.File) is { } fromDisk)
            return fromDisk;

        for (int attempt = 1; attempt <= 2; attempt++)
        {
            try
            {
                if (!File.Exists(exePath))
                    break;
                var file = await StorageFile.GetFileFromPathAsync(exePath);
                using var thumb = await file.GetThumbnailAsync(ThumbnailMode.SingleItem, 64, ThumbnailOptions.ResizeThumbnail);
                if (thumb is null)
                    break;
                // Read once into memory: the same bytes are shown now and kept for the next start.
                using var copy = new MemoryStream();
                await thumb.AsStreamForRead().CopyToAsync(copy);
                byte[] bytes = copy.ToArray();
                var image = new BitmapImage();
                await image.SetSourceAsync(new MemoryStream(bytes).AsRandomAccessStream());
                if (kept is { } target)
                    Keep(target.File, target.Prefix, bytes);
                return image;
            }
            catch (Exception ex)
            {
                if (attempt == 2)
                    Log.Warn($"No icon for {exePath}: {ex.Message}");
                else
                    await Task.Delay(150);
            }
        }

        Cache.Remove(exePath); // let a later request try again
        return null;
    }
}
