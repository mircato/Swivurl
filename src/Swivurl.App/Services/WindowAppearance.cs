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
    /// <param name="current">
    /// Where the window gets its settings later, when Windows switches between light and dark: settings
    /// reloaded from disk are a new object, and the one passed now would be out of date by then.
    /// </param>
    public static void Apply(Window window, Grid root, AppearanceSettings appearance, Func<AppearanceSettings>? current = null)
    {
        Track(window, root, current ?? (() => appearance));
        bool dark = IsDark(appearance);
        // "Same as Windows" is set explicitly too: the app's own idea of the system theme is read once at
        // start, so switching Windows between light and dark left open windows half in the old theme.
        root.RequestedTheme = dark ? ElementTheme.Dark : ElementTheme.Light;
        // Else the minimize and close buttons follow Windows: white on white with a light Swivurl in a dark Windows.
        window.AppWindow.TitleBar.PreferredTheme = dark ? Microsoft.UI.Windowing.TitleBarTheme.Dark : Microsoft.UI.Windowing.TitleBarTheme.Light;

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
    /// <summary>Open windows only: each is removed when it closes, so a closed window's tree is not kept alive.</summary>
    private static readonly List<(Window Window, Grid Root, Func<AppearanceSettings> Appearance)> Open = [];
    private static bool s_listening;

    /// <summary>The theme the user chose, with "same as Windows" resolved now.</summary>
    public static bool IsDark(AppearanceSettings appearance) => appearance.Theme switch
    {
        ThemeMode.Dark => true,
        ThemeMode.Light => false,
        _ => SystemIsDark(),
    };

    private static bool SystemIsDark()
    {
        var background = UiSettings.GetColorValue(Windows.UI.ViewManagement.UIColorType.Background);
        return background.R + background.G + background.B < 3 * 128;
    }

    private static void Track(Window window, Grid root, Func<AppearanceSettings> appearance)
    {
        lock (Open)
        {
            bool known = Open.RemoveAll(e => ReferenceEquals(e.Window, window)) > 0;
            Open.Add((window, root, appearance));
            if (!known)
                window.Closed += (_, _) => { lock (Open) Open.RemoveAll(e => ReferenceEquals(e.Window, window)); };
            if (s_listening)
                return;
            s_listening = true;
        }
        UiSettings.ColorValuesChanged += (_, _) => OnSystemColorsChanged();
    }

    /// <summary>Raised on a background thread; each window redraws on its own.</summary>
    private static void OnSystemColorsChanged()
    {
        List<(Window Window, Grid Root, Func<AppearanceSettings> Appearance)> open;
        lock (Open)
            open = [.. Open];
        foreach (var (window, root, current) in open)
        {
            window.DispatcherQueue?.TryEnqueue(() =>
            {
                try
                {
                    // Read on the window's thread, where the settings are changed.
                    var appearance = current();
                    if (appearance.Theme == ThemeMode.System)
                        Apply(window, root, appearance, current);
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
                {
                    // the window closed in the meantime
                }
            });
        }
    }
}
