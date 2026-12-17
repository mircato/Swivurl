using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Swivurl.Core.Models;

namespace Swivurl.App.Services;

/// <summary>Theme and backdrop from the user's settings, shared by every window.</summary>
public static class WindowAppearance
{
    public static void Apply(Window window, Grid root, AppearanceSettings appearance)
    {
        Track(window, root, appearance);
        bool dark = appearance.Theme switch
        {
            ThemeMode.Dark => true,
            ThemeMode.Light => false,
            _ => SystemIsDark(),
        };
        // "Same as Windows" is set explicitly too: the app's own idea of the system theme is read once at
        // start, so switching Windows between light and dark left open windows half in the old theme.
        root.RequestedTheme = dark ? ElementTheme.Dark : ElementTheme.Light;

        // Reuse the current backdrop when it already matches: replacing it makes the window flash.
        window.SystemBackdrop = appearance.Backdrop switch
        {
            BackdropKind.Mica => window.SystemBackdrop is MicaBackdrop { Kind: MicaKind.Base } m ? m : new MicaBackdrop(),
            BackdropKind.MicaAlt => window.SystemBackdrop is MicaBackdrop { Kind: MicaKind.BaseAlt } a ? a : new MicaBackdrop { Kind = MicaKind.BaseAlt },
            BackdropKind.Acrylic => window.SystemBackdrop as DesktopAcrylicBackdrop ?? new DesktopAcrylicBackdrop(),
            _ => null,
        };
        // The solid color comes from a style so it follows this window's theme, not the system's.
        root.Style = (Style)Application.Current.Resources["SwSolidWindow"];
        if (window.SystemBackdrop is null)
            root.ClearValue(Panel.BackgroundProperty);
        else
            root.Background = new SolidColorBrush(Colors.Transparent);

        Interop.WindowFrame.Apply(WinRT.Interop.WindowNative.GetWindowHandle(window), dark, appearance.Backdrop switch
        {
            BackdropKind.Mica => Interop.WindowFrame.Backdrop.Mica,
            BackdropKind.MicaAlt => Interop.WindowFrame.Backdrop.MicaAlt,
            BackdropKind.Acrylic => Interop.WindowFrame.Backdrop.Acrylic,
            _ => Interop.WindowFrame.Backdrop.Solid,
        });
    }

    // ---------------- following Windows' light/dark setting while windows are open ----------------

    private static readonly Windows.UI.ViewManagement.UISettings UiSettings = new();
    private static readonly List<(WeakReference<Window> Window, Grid Root, AppearanceSettings Appearance)> Open = [];
    private static bool s_listening;

    private static bool SystemIsDark()
    {
        var background = UiSettings.GetColorValue(Windows.UI.ViewManagement.UIColorType.Background);
        return background.R + background.G + background.B < 3 * 128;
    }

    private static void Track(Window window, Grid root, AppearanceSettings appearance)
    {
        lock (Open)
        {
            Open.RemoveAll(e => !e.Window.TryGetTarget(out var w) || ReferenceEquals(w, window));
            Open.Add((new WeakReference<Window>(window), root, appearance));
            if (s_listening)
                return;
            s_listening = true;
        }
        UiSettings.ColorValuesChanged += (_, _) => OnSystemColorsChanged();
    }

    /// <summary>Raised on a background thread; each window redraws on its own.</summary>
    private static void OnSystemColorsChanged()
    {
        List<(WeakReference<Window> Window, Grid Root, AppearanceSettings Appearance)> open;
        lock (Open)
            open = [.. Open];
        foreach (var (reference, root, appearance) in open)
        {
            if (appearance.Theme != ThemeMode.System || !reference.TryGetTarget(out var window))
                continue;
            window.DispatcherQueue?.TryEnqueue(() =>
            {
                try { Apply(window, root, appearance); }
                catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
                {
                    // the window closed in the meantime
                }
            });
        }
    }
}
