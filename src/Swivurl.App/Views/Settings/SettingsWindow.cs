using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Swivurl.App.Interop;
using Swivurl.App.Services;
using Swivurl.App.Views;
using Swivurl.Core.Diagnostics;
using Swivurl.Core.Platform;
using Windows.Graphics;
using static Swivurl.App.Services.Strings;

namespace Swivurl.App.Preferences;

/// <summary>
/// The settings window. Pages edit <see cref="AppHost.Settings"/> directly and call <see cref="Save"/>,
/// so a change applies to the next link immediately and the picker never works from a stale copy.
/// </summary>
internal sealed partial class SettingsWindow : Window
{
    private sealed record PageInfo(string Tag, string Glyph, Func<string> Title, Func<SettingsWindow, UIElement> Build, bool Footer = false);

    private static readonly PageInfo[] Pages =
    [
        new("general", "", () => T("General", "عام"), GeneralPage.Build),
        new("browsers", "", () => T("Browsers", "المتصفحات"), BrowsersPage.Build),
        new("rules", "", () => T("Rules", "القواعد"), RulesPage.Build),
        new("links", "", () => T("Link handling", "معالجة الروابط"), LinksPage.Build),
        new("history", "", () => T("History", "السجل"), HistoryPage.Build),
        new("appearance", "", () => T("Appearance", "المظهر"), AppearancePage.Build),
        new("about", "", () => T("About", "حول"), AboutPage.Build, Footer: true),
    ];

    public static string[] PageTags => [.. Pages.Select(p => p.Tag)];

    private readonly AppHost _host;
    private readonly nint _hwnd;
    private readonly Grid _root = new();
    private readonly Grid _titleBar = new() { Height = 48 };
    private readonly TextBlock _titleText = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    private readonly NavigationView _nav = new();
    private readonly InfoBar _status = new() { IsClosable = true, Margin = new Thickness(36, 8, 36, 0), MaxWidth = 928 };
    private readonly ScrollViewer _scroller = new() { HorizontalScrollMode = ScrollMode.Disabled };
    private string _current = "general";
    private bool _building;

    public AppHost Host => _host;
    public Core.Models.Settings Settings => _host.Settings;
    public XamlRoot XamlRoot => _root.XamlRoot;
    public string CurrentPage => _current;

    public SettingsWindow(AppHost host, string? page = null)
    {
        _host = host;
        _hwnd = Win32Interop.GetWindowFromWindowId(AppWindow.Id);

        var titleIcon = new Image { Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center };
        string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Swivurl.ico");
        if (File.Exists(iconPath))
        {
            titleIcon.Source = new BitmapImage(new Uri(iconPath));
            AppWindow.SetIcon(iconPath);
        }
        var titleRow = Ui.Row(titleIcon, _titleText);
        titleRow.Spacing = 12;
        _titleBar.Children.Add(titleRow);

        _nav.PaneDisplayMode = NavigationViewPaneDisplayMode.Left;
        _nav.IsBackButtonVisible = NavigationViewBackButtonVisible.Collapsed;
        _nav.IsSettingsVisible = false;
        _nav.IsPaneToggleButtonVisible = false;
        _nav.OpenPaneLength = 230;
        _nav.SelectionChanged += (_, e) =>
        {
            if (!_building && e.SelectedItemContainer?.Tag is string tag)
                ShowPage(tag);
        };

        var content = new Grid();
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _status.IsOpen = false;
        content.Children.Add(_status);
        Grid.SetRow(_scroller, 1);
        content.Children.Add(_scroller);
        _nav.Content = content;

        _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _root.Children.Add(_titleBar);
        Grid.SetRow(_nav, 1);
        _root.Children.Add(_nav);
        Content = _root;

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(_titleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = 760;
            presenter.PreferredMinimumHeight = 520;
        }

        Rebuild(page ?? "general");
        ApplyAppearance();

        bool capturing = Environment.GetEnvironmentVariable("SWIVURL_CAPTURE_SETTINGS") is { Length: > 0 };
        PlaceCentered(1040, capturing ? 1060 : 740);
        Activated += OnFirstActivated;
        // The caption buttons' width in pixels changes when the window moves to a screen with other scaling.
        AppWindow.Changed += (_, e) => { if (e.DidPositionChange || e.DidSizeChange) UpdateTitleBarInsets(); };
        Activated += OnActivated;
    }

    private bool _wasDefault = DefaultBrowserCheck.IsSwivurlDefault();

    /// <summary>Back from Windows Settings after "Set as default browser": update the General page.</summary>
    private void OnActivated(object sender, WindowActivatedEventArgs e)
    {
        if (e.WindowActivationState == WindowActivationState.Deactivated)
            return;
        bool isDefault = DefaultBrowserCheck.IsSwivurlDefault();
        if (isDefault == _wasDefault)
            return;
        _wasDefault = isDefault;
        if (_current == "general")
            Refresh();
    }

    /// <summary>Rebuilds everything, e.g. after the language changed.</summary>
    public void Rebuild(string? page = null)
    {
        _building = true;
        ApplyTo(_root);
        Title = SettingsTitle;
        _titleText.Text = SettingsTitle;
        UpdateTitleBarInsets();

        _nav.MenuItems.Clear();
        _nav.FooterMenuItems.Clear();
        foreach (var p in Pages)
        {
            var item = new NavigationViewItem { Content = p.Title(), Icon = Ui.Icon(p.Glyph), Tag = p.Tag };
            (p.Footer ? _nav.FooterMenuItems : _nav.MenuItems).Add(item);
        }
        _building = false;
        ShowPage(page ?? _current);
    }

    public void ShowPage(string tag)
    {
        var page = Pages.FirstOrDefault(p => p.Tag == tag) ?? Pages[0];
        bool samePage = page.Tag == _current;
        _current = page.Tag;

        var item = _nav.MenuItems.Concat(_nav.FooterMenuItems).OfType<NavigationViewItem>().FirstOrDefault(i => (string)i.Tag == page.Tag);
        if (item is not null && !ReferenceEquals(_nav.SelectedItem, item))
        {
            _building = true;
            _nav.SelectedItem = item;
            _building = false;
        }

        _status.IsOpen = false;
        double offset = samePage ? _scroller.VerticalOffset : 0; // a redraw keeps its place, another page starts at the top
        var body = Ui.Page();
        body.Children.Add(new TextBlock
        {
            Text = page.Title(),
            Style = (Style)Application.Current.Resources["TitleTextBlockStyle"],
            Margin = new Thickness(0, 12, 0, 8),
        });
        try
        {
            body.Children.Add(page.Build(this));
        }
        catch (Exception ex)
        {
            Log.Error($"Settings page '{page.Tag}' failed to build", ex);
            body.Children.Add(Ui.Text(Strings.T("This page could not be shown. The details are in the log.", "تعذّر عرض هذه الصفحة. التفاصيل موجودة في السجل التقني.") + "\n" + Strings.Reason(ex), secondary: true));
        }
        _scroller.Content = body;
        _scroller.UpdateLayout();
        _scroller.ChangeView(null, offset, null, disableAnimation: true);
    }

    /// <summary>Redraws the current page in place (keeps the scroll position).</summary>
    public void Refresh() => ShowPage(_current);

    public void Save() => _host.SaveSettings();

    public void Notify(string message, InfoBarSeverity severity = InfoBarSeverity.Success)
    {
        _status.Message = message;
        _status.Severity = severity;
        _status.IsOpen = true;
    }

    public void ApplyAppearance() => WindowAppearance.Apply(this, _root, Settings.Appearance, () => Settings.Appearance);

    // ---------------- dialogs and pickers ----------------

    public ContentDialog Dialog(string title, UIElement content, string primary)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = _root.XamlRoot,
            Title = title,
            Content = new ScrollViewer { Content = content, Padding = new Thickness(0, 0, 12, 0) },
            PrimaryButtonText = primary,
            CloseButtonText = Strings.Cancel,
            DefaultButton = ContentDialogButton.Primary,
            RequestedTheme = _root.ActualTheme,
            Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
        };
        ApplyTo(dialog);
        return dialog;
    }

    public async Task<bool> ConfirmAsync(string title, string body, string primary)
    {
        var dialog = Dialog(title, Ui.Text(body), primary);
        return await ShowDialogAsync(dialog) == ContentDialogResult.Primary;
    }

    private bool _dialogOpen;

    /// <summary>
    /// Shows a dialog unless one is already open. A window can show only one at a time: a quick double
    /// click used to start a second one, which throws and closed the app. The extra click now does nothing.
    /// </summary>
    public async Task<ContentDialogResult> ShowDialogAsync(ContentDialog dialog)
    {
        if (_dialogOpen)
            return ContentDialogResult.None;
        _dialogOpen = true;
        try
        {
            return await dialog.ShowAsync();
        }
        catch (System.Runtime.InteropServices.COMException ex)
        {
            Log.Warn($"A dialog could not be shown: {ex.Message}"); // e.g. one from another part of the app is open
            return ContentDialogResult.None;
        }
        finally
        {
            _dialogOpen = false;
        }
    }

    public async Task<string?> PickFileAsync(params string[] extensions)
    {
        var picker = new Microsoft.Windows.Storage.Pickers.FileOpenPicker(AppWindow.Id);
        foreach (var ext in extensions)
            picker.FileTypeFilter.Add(ext);
        var result = await picker.PickSingleFileAsync();
        return result?.Path;
    }

    public async Task<string?> PickSaveFileAsync(string suggestedName, string typeName, string extension)
    {
        var picker = new Microsoft.Windows.Storage.Pickers.FileSavePicker(AppWindow.Id)
        {
            SuggestedFileName = suggestedName,
        };
        picker.FileTypeChoices.Add(typeName, [extension]);
        var result = await picker.PickSaveFileAsync();
        return result?.Path;
    }

    // ---------------- window placement ----------------

    private void PlaceCentered(int widthDip, int heightDip)
    {
        double scale = Win32.GetDpiForWindow(_hwnd) / 96.0;
        if (scale <= 0) scale = 1;
        var work = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        int w = Math.Min((int)(widthDip * scale), work.Width - 40);
        int h = Math.Min((int)(heightDip * scale), work.Height - 40);
        AppWindow.MoveAndResize(new RectInt32(work.X + (work.Width - w) / 2, work.Y + (work.Height - h) / 2, w, h));
    }

    /// <summary>Keeps the title clear of the caption buttons, which stay on the right even in Arabic.</summary>
    private void UpdateTitleBarInsets()
    {
        double scale = Win32.GetDpiForWindow(_hwnd) / 96.0;
        if (scale <= 0) scale = 1;
        // Arabic mirrors the frame, so the caption buttons move to the left; either way they sit at the end
        // of the title bar's own flow, where the padding goes.
        WindowFrame.SetRightToLeft(_hwnd, Strings.IsRightToLeft);
        double captions = Math.Max(AppWindow.TitleBar.RightInset, AppWindow.TitleBar.LeftInset) / scale;
        _titleBar.Padding = new Thickness(16, 0, captions + 8, 0);
    }

    private async void OnFirstActivated(object sender, WindowActivatedEventArgs e)
    {
        Activated -= OnFirstActivated;
        UpdateTitleBarInsets();

        if (Environment.GetEnvironmentVariable("SWIVURL_CAPTURE_SETTINGS") is { Length: > 0 } dir)
        {
            await Task.Delay(1500);
            foreach (var tag in PageTags)
            {
                ShowPage(tag);
                await Task.Delay(900);
                await DevCapture.CaptureAsync(_root, Path.Combine(dir, $"settings-{tag}.png"));
            }
            if (Environment.GetEnvironmentVariable("SWIVURL_CAPTURE_EXIT") == "1")
                _host.Exit();
        }
    }
}
