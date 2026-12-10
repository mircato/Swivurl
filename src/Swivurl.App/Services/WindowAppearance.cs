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
        root.RequestedTheme = appearance.Theme switch
        {
            ThemeMode.Light => ElementTheme.Light,
            ThemeMode.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };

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

        bool dark = appearance.Theme switch
        {
            ThemeMode.Dark => true,
            ThemeMode.Light => false,
            _ => Application.Current.RequestedTheme == ApplicationTheme.Dark,
        };
        Interop.WindowFrame.Apply(WinRT.Interop.WindowNative.GetWindowHandle(window), dark, appearance.Backdrop switch
        {
            BackdropKind.Mica => Interop.WindowFrame.Backdrop.Mica,
            BackdropKind.MicaAlt => Interop.WindowFrame.Backdrop.MicaAlt,
            BackdropKind.Acrylic => Interop.WindowFrame.Backdrop.Acrylic,
            _ => Interop.WindowFrame.Backdrop.Solid,
        });
    }
}
