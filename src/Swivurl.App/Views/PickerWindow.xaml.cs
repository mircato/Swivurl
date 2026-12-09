using System.Collections.ObjectModel;
using System.Diagnostics;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Swivurl.App.Interop;
using Swivurl.App.Services;
using Swivurl.Core.Diagnostics;
using Swivurl.Core.Ipc;
using Swivurl.Core.Models;
using Swivurl.Core.Platform;
using Swivurl.Core.Routing;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;
using Windows.System;

namespace Swivurl.App.Views;

public sealed partial class PickerWindow : Window
{
    private const int WidthDip = 460;
    private const int MaxVisibleItems = 7;

    private readonly AppHost _host;
    private readonly nint _hwnd;
    private LaunchRequest _request = new();
    private Settings _settings = new();
    private bool _dismissing;
    private bool _focusPending;

    public ObservableCollection<BrowserItem> Items { get; } = [];

    public PickerWindow(AppHost host)
    {
        _host = host;
        InitializeComponent();
        _hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(DragArea);

        var presenter = OverlappedPresenter.Create();
        presenter.IsResizable = false;
        presenter.IsMaximizable = false;
        presenter.IsMinimizable = false;
        presenter.SetBorderAndTitleBar(hasBorder: true, hasTitleBar: false);
        AppWindow.SetPresenter(presenter);
        AppWindow.IsShownInSwitchers = true;
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Swivurl.ico"));

        // Closing only hides: the app stays resident so the next link opens instantly.
        AppWindow.Closing += (_, e) =>
        {
            e.Cancel = true;
            Dismiss();
            _host.Cancelled();
        };

        Root.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler(OnRootKeyDown), handledEventsToo: true);

        // Activation moves focus to the first focusable control, so the list is focused afterwards.
        Activated += (_, e) =>
        {
            if (e.WindowActivationState != WindowActivationState.Deactivated && _focusPending)
            {
                _focusPending = false;
                DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, FocusInitialItem);
            }
        };
    }

    // ---------------- showing ----------------

    public void Present(LaunchRequest request, Settings settings)
    {
        _request = request;
        _settings = settings;
        _dismissing = false;

        ApplyAppearance();
        ApplyStrings();
        ErrorBar.IsOpen = false;

        bool hasLink = !string.IsNullOrEmpty(request.Url);
        LinkCard.Visibility = Vis(hasLink);
        BrowserList.Visibility = Vis(hasLink);
        Footer.Visibility = Vis(hasLink);
        ReadyPanel.Visibility = Vis(!hasLink);

        int rows;
        if (hasLink)
        {
            FillLink(request);
            FillBrowsers(request);
            rows = Math.Max(1, Math.Min(Items.Count, MaxVisibleItems));
            if (Items.Count == 0)
                ShowError(Strings.NoBrowsers);
        }
        else
        {
            FillReady();
            rows = 0;
        }

        int heightDip = hasLink ? 40 + 86 + rows * 54 + 104 : 330;
        PlaceOnCursorMonitor(WidthDip, heightDip);

        _focusPending = true;
        AppWindow.Show(activateWindow: true);
        Activate();
        Win32.SetForegroundWindow(_hwnd);

        if (Environment.GetEnvironmentVariable("SWIVURL_CAPTURE") is { Length: > 0 } capturePath)
            _ = DevCapture.SaveAsync(Root, capturePath, _host);
    }

    public void Dismiss()
    {
        if (_dismissing)
            return;
        _dismissing = true;
        AppWindow.Hide();
    }

    private void FillLink(LaunchRequest request)
    {
        string url = request.Url!;
        HostText.Text = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? RememberedSites.HostOf(uri) : url;
        UrlText.Text = url;
        ToolTipService.SetToolTip(UrlText, url);

        bool hasSource = !string.IsNullOrEmpty(request.SourceApp);
        SourceBadge.Visibility = Vis(hasSource);
        if (hasSource)
            SourceText.Text = Strings.FromApp(SourceAppDetector.FriendlyName(request.SourceApp!));

        PrivateCheck.IsChecked = request.SuggestedPrivate;
        RememberCheck.IsChecked = false;
        RememberCheck.Content = Strings.RememberFor(uri is null ? url : RememberedSites.HostOf(uri));
        RememberCheck.Visibility = Vis(uri is not null);
        CopyIcon.Glyph = "";
    }

    private void FillBrowsers(LaunchRequest request)
    {
        Items.Clear();
        var visible = _settings.Browsers.Where(b => b.IsInstalled && !b.Hidden).ToList();
        for (int i = 0; i < visible.Count; i++)
        {
            var b = visible[i];
            var item = new BrowserItem(b, i, b.Id == request.SuggestedBrowserId, b.Profile);
            Items.Add(item);
            _ = LoadIconAsync(item);
        }
    }

    private static async Task LoadIconAsync(BrowserItem item) =>
        item.Icon = await IconCache.GetAsync(item.Entry.ExecutablePath);

    private void FillReady()
    {
        bool isDefault = DefaultBrowserCheck.IsSwivurlDefault();
        ReadyTitle.Text = Strings.ReadyTitle;
        ReadyBody.Text = isDefault ? Strings.IsDefaultBody : Strings.ReadyBody;
        SetDefaultButton.Content = Strings.SetDefault;
        SetDefaultButton.Visibility = Vis(!isDefault);
        ReadyStatus.Text = "";
    }

    private void FocusInitialItem()
    {
        if (Items.Count == 0)
        {
            (ReadyPanel.Visibility == Visibility.Visible ? SetDefaultButton : (Control)BrowserList).Focus(FocusState.Programmatic);
            return;
        }
        int index = Math.Max(0, Items.ToList().FindIndex(i => i.IsSuggested));
        BrowserList.SelectedIndex = index;
        BrowserList.ScrollIntoView(Items[index]);

        // The item container may not exist until the list has been laid out once.
        if (BrowserList.ContainerFromIndex(index) is ListViewItem container)
            container.Focus(FocusState.Keyboard);
        else
            BrowserList.Focus(FocusState.Keyboard); // ListView forwards focus to its selected item
    }

    // ---------------- choosing ----------------

    private void OnItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is BrowserItem item)
            Open(item, forcePrivate: Win32.IsKeyDown(Win32.VK_SHIFT));
    }

    private void OnPrivateClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is BrowserItem item)
            Open(item, forcePrivate: true);
    }

    private void Open(BrowserItem item, bool forcePrivate)
    {
        if (_request.Url is null)
            return;
        bool openPrivate = forcePrivate || PrivateCheck.IsChecked == true;
        try
        {
            _host.Open(item.Entry, _request.Url, openPrivate, RememberCheck.IsChecked == true, _request.SourceApp);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or ArgumentException or IOException)
        {
            Log.Error($"Opening {item.Name} failed", ex);
            ShowError(Strings.OpenFailed(item.Name));
        }
    }

    private void OnRootKeyDown(object sender, KeyRoutedEventArgs e)
    {
        bool shift = Win32.IsKeyDown(Win32.VK_SHIFT);
        bool ctrl = Win32.IsKeyDown(Win32.VK_CONTROL);

        if (e.Key == VirtualKey.Escape)
        {
            e.Handled = true;
            Dismiss();
            _host.Cancelled();
            return;
        }

        if (ctrl && e.Key == VirtualKey.C && UrlText.SelectedText.Length == 0)
        {
            e.Handled = true;
            CopyLink();
            return;
        }

        int number = e.Key switch
        {
            >= VirtualKey.Number1 and <= VirtualKey.Number9 => e.Key - VirtualKey.Number0,
            >= VirtualKey.NumberPad1 and <= VirtualKey.NumberPad9 => e.Key - VirtualKey.NumberPad0,
            _ => 0,
        };
        if (number > 0 && number <= Items.Count && !ctrl)
        {
            e.Handled = true;
            Open(Items[number - 1], forcePrivate: shift);
        }
    }

    // ---------------- chrome ----------------

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        Dismiss();
        _host.Cancelled();
    }

    private void OnCopyClick(object sender, RoutedEventArgs e) => CopyLink();

    private void CopyLink()
    {
        if (_request.Url is null)
            return;
        var package = new DataPackage();
        package.SetText(_request.Url);
        Clipboard.SetContent(package);
        CopyIcon.Glyph = ""; // checkmark
    }

    private void OnSetDefaultClick(object sender, RoutedEventArgs e)
    {
        if (!File.Exists(AppHost.LauncherPath))
        {
            ReadyStatus.Text = Strings.LauncherMissing;
            return;
        }
        try
        {
            BrowserRegistration.Register(AppHost.LauncherPath);
            Process.Start(new ProcessStartInfo(BrowserRegistration.DefaultAppsSettingsUri) { UseShellExecute = true })?.Dispose();
            ReadyStatus.Text = Strings.SetDefaultNext;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.ComponentModel.Win32Exception)
        {
            Log.Error("Registering as a browser failed", ex);
            ReadyStatus.Text = ex.Message;
        }
    }

    private void OnSuggestedLoaded(object sender, RoutedEventArgs e) => ((TextBlock)sender).Text = Strings.Suggested;

    private void OnPrivateButtonLoaded(object sender, RoutedEventArgs e) =>
        ToolTipService.SetToolTip((DependencyObject)sender, Strings.OpenPrivateTooltip);

    private void ShowError(string message)
    {
        ErrorBar.Message = message;
        ErrorBar.IsOpen = true;
    }

    private void ApplyStrings()
    {
        Root.FlowDirection = Strings.Flow;
        PrivateCheck.Content = Strings.PrivateWindow;
        HintText.Text = Strings.Hint;
        ToolTipService.SetToolTip(CopyButton, Strings.CopyLink);
        ToolTipService.SetToolTip(CloseButton, Strings.Close);
    }

    private void ApplyAppearance()
    {
        Root.RequestedTheme = _settings.Appearance.Theme switch
        {
            ThemeMode.Light => ElementTheme.Light,
            ThemeMode.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };

        SystemBackdrop = _settings.Appearance.Backdrop switch
        {
            BackdropKind.Mica => SystemBackdrop as MicaBackdrop is { Kind: Microsoft.UI.Composition.SystemBackdrops.MicaKind.Base } m ? m : new MicaBackdrop(),
            BackdropKind.MicaAlt => new MicaBackdrop { Kind = Microsoft.UI.Composition.SystemBackdrops.MicaKind.BaseAlt },
            BackdropKind.Acrylic => new DesktopAcrylicBackdrop(),
            _ => null,
        };
        Root.Background = SystemBackdrop is null
            ? (Brush)Application.Current.Resources["SolidBackgroundFillColorBaseBrush"]
            : new SolidColorBrush(Colors.Transparent);
    }

    /// <summary>Centered on the monitor the mouse is on: that is where the user just clicked.</summary>
    private void PlaceOnCursorMonitor(int widthDip, int heightDip)
    {
        Win32.GetCursorPos(out var cursor);
        var area = DisplayArea.GetFromPoint(new PointInt32(cursor.X, cursor.Y), DisplayAreaFallback.Nearest);
        double scale = Win32.GetDpiForWindow(_hwnd) / 96.0;
        if (scale <= 0) scale = 1;

        var work = area.WorkArea;
        int w = (int)(widthDip * scale);
        int h = Math.Min((int)(heightDip * scale), work.Height - 40);
        AppWindow.MoveAndResize(new RectInt32(work.X + (work.Width - w) / 2, work.Y + (work.Height - h) / 2, w, h));
    }

    private static Visibility Vis(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
}
