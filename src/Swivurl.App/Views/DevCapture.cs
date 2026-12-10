using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using Swivurl.App.Services;
using Swivurl.Core.Diagnostics;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Swivurl.App.Views;

/// <summary>
/// Development aid: with SWIVURL_CAPTURE=path.png the picker saves a picture of itself once icons have
/// loaded, so UI changes can be checked without a screenshot tool. SWIVURL_CAPTURE_EXIT=1 then quits.
/// </summary>
internal static class DevCapture
{
    public static async Task SaveAsync(FrameworkElement root, string path, AppHost host)
    {
        await Task.Delay(1500);
        await CaptureAsync(root, path);

        if (Environment.GetEnvironmentVariable("SWIVURL_CAPTURE_EXIT") == "1")
            host.Exit();
    }

    public static async Task CaptureAsync(FrameworkElement root, string path)
    {
        try
        {
            // The Mica backdrop is not part of the visual tree, so give the capture a solid theme background.
            // Use the window's own theme, not the app-level brush (which follows the system theme).
            if (root is Microsoft.UI.Xaml.Controls.Panel panel)
                panel.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(root.ActualTheme == ElementTheme.Light
                    ? Windows.UI.Color.FromArgb(255, 243, 243, 243)
                    : Windows.UI.Color.FromArgb(255, 32, 32, 32));
            var bitmap = new RenderTargetBitmap();
            await bitmap.RenderAsync(root);
            var pixels = await bitmap.GetPixelsAsync();

            using var stream = new InMemoryRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
            double dpi = 96 * root.XamlRoot.RasterizationScale;
            encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
                (uint)bitmap.PixelWidth, (uint)bitmap.PixelHeight, dpi, dpi, pixels.ToArray());
            await encoder.FlushAsync();

            stream.Seek(0);
            await using var file = File.Create(path);
            await stream.AsStreamForRead().CopyToAsync(file);
            Log.Info($"Captured {path}");
        }
        catch (Exception ex)
        {
            Log.Error("Capture failed", ex);
        }
    }
}
