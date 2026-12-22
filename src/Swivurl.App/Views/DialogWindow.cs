using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Swivurl.App.Interop;
using Swivurl.App.Services;
using Swivurl.Core.Storage;
using Windows.Graphics;

namespace Swivurl.App.Views;

/// <summary>
/// The small fixed-size windows that run on their own, without the rest of the app: the installer
/// (<see cref="SetupWindow"/>) and a single message (<see cref="MessageWindow"/>). Language and theme are
/// the ones chosen in Swivurl, when it has settings.
/// </summary>
internal abstract partial class DialogWindow : Window
{
    private readonly Grid _titleBar = new() { Height = 44 };
    private readonly ContentControl _page = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    private readonly Core.Models.Settings _settings;

    protected Grid Root { get; } = new();

    /// <summary>Applies the language first, so a derived constructor can word its texts.</summary>
    protected DialogWindow()
    {
        _settings = SettingsStore.Default.Exists ? SettingsStore.Default.Load() : new Core.Models.Settings();
        Strings.Apply(_settings.Appearance.Language);
    }

    protected void BuildFrame(string title, int widthDip, int heightDip)
    {
        Title = title;
        string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Swivurl.ico");
        var titleIcon = new Image { Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center };
        if (File.Exists(iconPath))
        {
            titleIcon.Source = new BitmapImage(new Uri(iconPath));
            AppWindow.SetIcon(iconPath);
        }
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, VerticalAlignment = VerticalAlignment.Center };
        titleRow.Children.Add(titleIcon);
        titleRow.Children.Add(new TextBlock { Text = Title, FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
        _titleBar.Children.Add(titleRow);

        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Root.Children.Add(_titleBar);
        Grid.SetRow(_page, 1);
        Root.Children.Add(_page);
        Strings.ApplyTo(Root);
        Content = Root;

        WindowFrame.SetRightToLeft(Microsoft.UI.Win32Interop.GetWindowFromWindowId(AppWindow.Id), Strings.IsRightToLeft);
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(_titleBar);
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
        }
        WindowAppearance.Apply(this, Root, _settings.Appearance);
        PlaceCentered(widthDip, heightDip);
        Activated += (_, _) => UpdateTitleBarInsets();
        AppWindow.Changed += (_, e) => { if (e.DidPositionChange || e.DidSizeChange) UpdateTitleBarInsets(); };
    }

    protected void Show(UIElement body, params Button[] buttons)
    {
        var grid = new Grid { Padding = new Thickness(40, 8, 40, 28) };
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.Children.Add(body);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var b in buttons)
            row.Children.Add(b);
        Grid.SetRow(row, 1);
        grid.Children.Add(row);
        _page.Content = grid;
    }

    protected static UIElement Header(string title, string? subtitle, bool done = false, bool error = false)
    {
        var row = new Grid { ColumnSpacing = 20 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var art = new Grid { Width = 88, Height = 88, VerticalAlignment = VerticalAlignment.Top };
        string logo = Path.Combine(AppContext.BaseDirectory, "Assets", "Logo.png");
        if (File.Exists(logo))
            art.Children.Add(new Image { Source = new BitmapImage(new Uri(logo)), Width = 88, Height = 88 });
        if (done || error)
        {
            var badge = Preferences.Ui.Themed<Border>("Border",
                ("Background", error ? "SystemFillColorCriticalBrush" : "SystemFillColorSuccessBrush"),
                ("BorderBrush", "SolidBackgroundFillColorBaseBrush"));
            badge.Width = 34; badge.Height = 34; badge.CornerRadius = new CornerRadius(17);
            badge.HorizontalAlignment = HorizontalAlignment.Right; badge.VerticalAlignment = VerticalAlignment.Bottom;
            badge.Margin = new Thickness(0, 0, -8, -8);
            badge.BorderThickness = new Thickness(3);
            badge.Child = new FontIcon { Glyph = error ? "\uE711" : "\uE73E", FontSize = 14, Foreground = new SolidColorBrush(Microsoft.UI.Colors.White) };
            art.Children.Add(badge);
        }
        row.Children.Add(art);

        var text = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = title, Style = (Style)Application.Current.Resources["TitleTextBlockStyle"], TextWrapping = TextWrapping.Wrap });
        if (subtitle is not null)
            text.Children.Add(new TextBlock { Text = subtitle, Style = Secondary, TextWrapping = TextWrapping.Wrap });
        Grid.SetColumn(text, 1);
        row.Children.Add(text);
        return row;
    }

    // Styles, not brushes looked up in code: a style's ThemeResource follows the theme chosen in Swivurl,
    // a brush from Application.Current.Resources follows Windows' and clashes when the two differ.
    protected static Border Card(UIElement child) => new()
    {
        Child = child,
        Padding = new Thickness(18, 14, 18, 14),
        Style = Preferences.Ui.Style("SwCard"),
    };

    protected static Button Accent(string text) => new()
    {
        Content = text,
        MinWidth = 110,
        Style = (Style)Application.Current.Resources["AccentButtonStyle"],
    };

    protected static Style Secondary => Preferences.Ui.Style("SwSecondaryText");

    /// <summary>Keeps the title clear of the caption buttons, which stay on the right in Arabic too.</summary>
    private void UpdateTitleBarInsets()
    {
        double scale = Scale();
        // The caption buttons follow the frame: on the right, or on the left once it is mirrored for Arabic.
        // Either way they are at the end of the title bar's own flow, where the padding goes.
        double captions = Math.Max(AppWindow.TitleBar.RightInset, AppWindow.TitleBar.LeftInset) / scale;
        _titleBar.Padding = new Thickness(16, 0, captions + 8, 0);
    }

    private double Scale()
    {
        double scale = Win32.GetDpiForWindow(Microsoft.UI.Win32Interop.GetWindowFromWindowId(AppWindow.Id)) / 96.0;
        return scale > 0 ? scale : 1;
    }

    protected void PlaceCentered(int widthDip, int heightDip)
    {
        double scale = Scale();
        var work = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        int w = Math.Min((int)(widthDip * scale), work.Width), h = Math.Min((int)(heightDip * scale), work.Height);
        AppWindow.MoveAndResize(new RectInt32(work.X + (work.Width - w) / 2, work.Y + (work.Height - h) / 2, w, h));
    }
}
