using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Swivurl.Core.Platform;
using static Swivurl.App.Services.Strings;

namespace Swivurl.App.Views;

/// <summary>
/// One message or question from the launcher or the setup, which have no UI of their own, in the look of
/// the app (<see cref="AppDialog"/> starts it). The text comes translated; its first paragraph is the title.
/// The answer goes back as the exit code.
/// </summary>
internal sealed partial class MessageWindow : DialogWindow
{
    private const int WidthDip = 560, MinHeightDip = 240, MaxHeightDip = 620;

    public static int Result { get; private set; } = AppDialog.Dismissed;

    public MessageWindow(string kind, string text)
    {
        BuildFrame("Swivurl", WidthDip, MinHeightDip);

        var (title, details) = NativeDialog.Split(text);
        var body = new StackPanel { Spacing = 18, Margin = new Thickness(0, 0, 0, 24) };
        body.Children.Add(Header(title, kind == AppDialog.Error ? null : details, done: kind == AppDialog.Info, error: kind == AppDialog.Error));
        if (kind == AppDialog.Error && details is not null)
            // Selectable: the system's own words are what someone searches for or sends along.
            body.Children.Add(Card(new TextBlock { Text = details, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true }));
        var scroll = new ScrollViewer { Content = body };

        Button main;
        if (kind == AppDialog.Uninstall)
        {
            main = Accent(T("Uninstall", "إلغاء التثبيت"));
            main.Click += (_, _) => Finish(AppDialog.Confirmed);
            var cancel = new Button { Content = Cancel, MinWidth = 110 };
            cancel.Click += (_, _) => Finish(AppDialog.Dismissed);
            Show(scroll, cancel, main);
        }
        else
        {
            main = Accent(Services.Strings.Close);
            main.Click += (_, _) => Finish(AppDialog.Dismissed);
            Show(scroll, main);
        }

        var escape = new KeyboardAccelerator { Key = Windows.System.VirtualKey.Escape };
        escape.Invoked += (_, e) => { e.Handled = true; Finish(AppDialog.Dismissed); };
        Root.KeyboardAccelerators.Add(escape);
        Root.KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden; // no "Esc" tooltip over the window

        Root.Loaded += (_, _) =>
        {
            // As tall as the text needs: translations and system messages differ a lot in length.
            double wanted = Root.ActualHeight - scroll.ViewportHeight + scroll.ExtentHeight;
            PlaceCentered(WidthDip, (int)Math.Clamp(Math.Ceiling(wanted) + 2, MinHeightDip, MaxHeightDip));
            main.Focus(FocusState.Programmatic);
        };
    }

    private void Finish(int result)
    {
        Result = result;
        Close();
        Application.Current.Exit();
    }
}
