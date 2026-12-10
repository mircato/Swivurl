using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Swivurl.Core.Diagnostics;
using Windows.Storage;
using Windows.Storage.FileProperties;

namespace Swivurl.App.Services;

/// <summary>
/// Browser icons from their executables, loaded once per app session. Requests for the same file share
/// one load: several links arriving together used to start parallel thumbnail reads of the same exe,
/// and the shell rejected the overlapping ones.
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

    private static async Task<ImageSource?> LoadOnceAsync(string exePath)
    {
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
                var image = new BitmapImage();
                await image.SetSourceAsync(thumb);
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
