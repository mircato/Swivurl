using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Swivurl.App.Interop;
using Swivurl.App.Services;
using Swivurl.Core.Models;
using Swivurl.Core.Routing;
using Windows.Graphics;
using static Swivurl.App.Services.Strings;

namespace Swivurl.App.Views;

/// <summary>
/// The small strip that appears in the corner of the screen after a link is copied: a button for each
/// browser (the one a rule picks comes first), one for the full picker, and one to close it. It does not
/// take the keyboard from the app the user is in, and goes away by itself unless the mouse is on it.
/// One window, reused for every copy, like the picker.
/// </summary>
internal sealed partial class ClipboardToast : Window
{
    private const int WidthDip = 540, HeightDip = 64, MarginDip = 12, MaxBrowsers = 5;
    private static readonly TimeSpan ShownFor = TimeSpan.FromSeconds(8), AfterPointerLeaves = TimeSpan.FromSeconds(3);

    private readonly AppHost _host;
    private readonly nint _hwnd;
    private readonly Grid _root = new() { Padding = new Thickness(14, 4, 8, 4), ColumnSpacing = 10 };
    private readonly TextBlock _hostText = new() { FontSize = 14, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, TextReadingOrder = TextReadingOrder.DetectFromContent };
    private readonly TextBlock _detail = new() { FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1, FlowDirection = FlowDirection.LeftToRight };
    private readonly StackPanel _browsers = new() { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _more = IconButton("");
    private readonly Button _close = IconButton("", 12);
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _timer;
    private Settings _settings = new();
    private string _url = "";
    private string? _source;

    public bool IsShowing { get; private set; }

    public ClipboardToast(AppHost host)
    {
        _host = host;
        _hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        Title = "Swivurl";

        var presenter = OverlappedPresenter.Create();
        presenter.IsResizable = false;
        presenter.IsMaximizable = false;
        presenter.IsMinimizable = false;
        presenter.IsAlwaysOnTop = true;
        presenter.SetBorderAndTitleBar(hasBorder: true, hasTitleBar: false);
        AppWindow.SetPresenter(presenter);
        AppWindow.IsShownInSwitchers = false;
        AppWindow.Closing += (_, e) => { e.Cancel = true; Hide(); };

        _root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = Preferences.Ui.Themed<FontIcon>("FontIcon", ("Foreground", "AccentTextFillColorPrimaryBrush"));
        icon.Glyph = "";
        icon.FontSize = 18;
        icon.VerticalAlignment = VerticalAlignment.Center;
        _root.Children.Add(icon);

        _detail.Style = Preferences.Ui.Style("SwSecondaryText");
        _detail.FontSize = 11;
        _hostText.Style = Preferences.Ui.Style("SwText");
        _hostText.FontSize = 14;
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1, Children = { _hostText, _detail } };
        Grid.SetColumn(text, 1);
        _root.Children.Add(text);

        Grid.SetColumn(_browsers, 2);
        _root.Children.Add(_browsers);

        _more.Click += (_, _) => { Hide(); _host.OpenCopiedInPicker(_url, _source); };
        Grid.SetColumn(_more, 3);
        _root.Children.Add(_more);

        _close.Click += (_, _) => Hide();
        Grid.SetColumn(_close, 4);
        _root.Children.Add(_close);

        Content = _root;

        _timer = DispatcherQueue.CreateTimer();
        _timer.IsRepeating = false;
        _timer.Tick += (_, _) => Hide();
        // Reading or reaching for a button: stay until the mouse leaves, then a few more seconds.
        _root.PointerEntered += (_, _) => _timer.Stop();
        _root.PointerExited += (_, _) => Restart(AfterPointerLeaves);
    }

    private static Button IconButton(string glyph, double size = 14) => new()
    {
        Width = 34,
        Height = 34,
        Padding = new Thickness(0),
        VerticalAlignment = VerticalAlignment.Center,
        Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
        BorderThickness = new Thickness(0),
        Content = new FontIcon { Glyph = glyph, FontSize = size },
    };

    private void Restart(TimeSpan after)
    {
        _timer.Stop();
        _timer.Interval = after;
        _timer.Start();
    }

    /// <summary>Shows <paramref name="url"/> (already checked to be one web link), replacing any link shown before.</summary>
    public void Show(string url, string? source, Settings settings)
    {
        _settings = settings;
        _url = url;
        _source = source;

        ApplyTo(_root);
        WindowAppearance.Apply(this, _root, settings.Appearance, () => _settings.Appearance);

        // What the browser would really get: the site inside a redirect, without tracking.
        var plan = RoutePlanner.Plan(url, RouteContext.Create(source, settings.General.WeekendDays), settings, applyRewrites: false);
        string shown = settings.General.UnwrapRedirects ? RedirectUnwrapper.Target(plan.Url) : plan.Url;
        _hostText.Text = Uri.TryCreate(shown, UriKind.Absolute, out var uri) ? RememberedSites.HostOf(uri) : shown;
        _detail.Opacity = 1;
        ShowDetail(shown, isMessage: false);

        FillBrowsers(plan.Browser?.Id);
        ToolTipService.SetToolTip(_more, MoreChoices);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_more, MoreChoices);
        ToolTipService.SetToolTip(_close, Strings.Close);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_close, Strings.Close);

        PlaceInCorner();
        // Never takes the keyboard: the user is typing somewhere else and only copied a link.
        AppWindow.Show(activateWindow: false);
        IsShowing = true;
        Restart(ShownFor);

        if (Environment.GetEnvironmentVariable("SWIVURL_CAPTURE_TOAST") is { Length: > 0 } capturePath)
            _ = DevCapture.SaveAsync(_root, capturePath, _host);
    }

    private void FillBrowsers(string? suggestedId)
    {
        _browsers.Children.Clear();
        var installed = _settings.Browsers.Where(b => b.IsInstalled).ToList();
        var visible = installed.Where(b => !b.Hidden || b.Id == suggestedId).ToList();
        if (visible.Count == 0)
            visible = installed;
        // The rule's browser first, so the likeliest choice is the nearest one.
        var ordered = visible.OrderBy(b => b.Id == suggestedId ? 0 : 1).Take(MaxBrowsers);

        foreach (var browser in ordered)
        {
            var image = new Image { Width = 22, Height = 22 };
            var button = new Button
            {
                Width = 38,
                Height = 38,
                Padding = new Thickness(0),
                Content = image,
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderThickness = new Thickness(browser.Id == suggestedId ? 1.5 : 0),
            };
            if (browser.Id == suggestedId)
                button.BorderBrush = Preferences.Ui.Themed<Border>("Border", ("Background", "AccentFillColorDefaultBrush")).Background;
            string name = browser.Name + (browser.Profile is { Length: > 0 } p ? $" ({p})" : "");
            ToolTipService.SetToolTip(button, OpenInBrowserTip(name));
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, name);
            button.Click += (_, _) => Open(browser, name);
            _browsers.Children.Add(button);
            _ = LoadIconAsync(image, browser.ExecutablePath);
        }
    }

    private static async Task LoadIconAsync(Image image, string exePath) =>
        image.Source = await IconCache.GetAsync(exePath);

    private void Open(BrowserEntry browser, string name)
    {
        // Shift, as in the picker: a private window.
        bool openPrivate = Win32.GetKeyState(Win32.VK_SHIFT) < 0;
        if (_host.OpenCopied(browser, _url, openPrivate, _source))
        {
            Hide();
            return;
        }
        ShowDetail(OpenFailed(name), isMessage: true);
        Restart(AfterPointerLeaves);
    }

    /// <summary>
    /// The link on one line under its site, or a message in the place of both: beside the browser buttons
    /// one line has no room for a sentence with a browser's name in it.
    /// </summary>
    private void ShowDetail(string text, bool isMessage)
    {
        _hostText.Visibility = isMessage ? Visibility.Collapsed : Visibility.Visible;
        _detail.TextWrapping = isMessage ? TextWrapping.Wrap : TextWrapping.NoWrap;
        _detail.MaxLines = isMessage ? 3 : 1;
        _detail.FlowDirection = isMessage && IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        _detail.Text = text;
        ToolTipService.SetToolTip(_detail, text);
    }

    public void Hide()
    {
        _timer.Stop();
        if (!IsShowing)
            return;
        IsShowing = false;
        AppWindow.Hide();
    }

    /// <summary>
    /// The bottom corner of the screen the mouse is on, where notifications appear: the right one, or
    /// the left one in Arabic.
    /// </summary>
    private void PlaceInCorner()
    {
        Win32.GetCursorPos(out var cursor);
        var work = DisplayArea.GetFromPoint(new PointInt32(cursor.X, cursor.Y), DisplayAreaFallback.Nearest).WorkArea;

        // On that screen first, so the size below uses its scaling.
        AppWindow.Move(new PointInt32(work.X + work.Width / 2, work.Y + work.Height / 2));
        double scale = Win32.GetDpiForWindow(_hwnd) / 96.0;
        if (scale <= 0) scale = 1;

        int w = Math.Min((int)(WidthDip * scale), work.Width - 20);
        int h = (int)(HeightDip * scale);
        int margin = (int)(MarginDip * scale);
        int x = IsRightToLeft ? work.X + margin : work.X + work.Width - w - margin;
        AppWindow.MoveAndResize(new RectInt32(x, work.Y + work.Height - h - margin, w, h));
    }
}
