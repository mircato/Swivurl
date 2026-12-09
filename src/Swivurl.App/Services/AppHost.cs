using System.Globalization;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Swivurl.App.Interop;
using Swivurl.App.Views;
using Swivurl.Core.Diagnostics;
using Swivurl.Core.Ipc;
using Swivurl.Core.Launching;
using Swivurl.Core.Models;
using Swivurl.Core.Platform;
using Swivurl.Core.Routing;
using Swivurl.Core.Storage;

namespace Swivurl.App.Services;

/// <summary>Owns the app's long-lived pieces: settings, the pipe server, the tray icon and the picker.</summary>
public sealed class AppHost(DispatcherQueue dispatcher)
{
    private readonly SettingsStore _store = SettingsStore.Default;
    private readonly HistoryStore _history = HistoryStore.Default;
    private readonly CancellationTokenSource _shutdown = new();
    private PickerWindow? _picker;
    private TrayIcon? _tray;

    public Settings Settings { get; private set; } = new();

    public static string LauncherPath => Path.Combine(AppContext.BaseDirectory, "Swivurl.exe");

    public void Start(LaunchRequest initial)
    {
        Settings = LoadAndSync();
        Strings.Apply(Settings.Appearance.Language);

        _picker = new PickerWindow(this);
        if (Settings.General.KeepRunningInTray)
            CreateTray();

        _ = Task.Run(() => PipeChannel.ServeAsync(
            request => dispatcher.TryEnqueue(() => Handle(request)), _shutdown.Token));

        Log.Info($"App started; initial link: {(initial.Url is null ? "none" : "yes")}");
        Handle(initial);
    }

    /// <summary>Every request reloads settings, so edits made elsewhere apply to the next link.</summary>
    public void Handle(LaunchRequest request)
    {
        Settings = _store.Load();
        Strings.Apply(Settings.Appearance.Language);
        _picker!.Present(request, Settings);
    }

    public void Open(BrowserEntry browser, string url, bool openPrivate, bool remember, string? sourceApp)
    {
        new RouteExecutor(Settings, _history).OpenInBrowser(browser, url, openPrivate, sourceApp);

        if (remember)
            RememberChoice(url, browser, openPrivate);

        _picker!.Dismiss();
        if (!Settings.General.KeepRunningInTray)
            Exit();
    }

    /// <summary>Picker was closed without choosing.</summary>
    public void Cancelled()
    {
        if (!Settings.General.KeepRunningInTray)
            Exit();
    }

    public void Exit()
    {
        _shutdown.Cancel();
        _tray?.Dispose();
        _tray = null;
        Log.Info("App exiting");
        Application.Current.Exit();
    }

    private void RememberChoice(string url, BrowserEntry browser, bool openPrivate)
    {
        if (RememberedSites.Remember(Settings, url, browser, openPrivate) is { } rule)
        {
            _store.Save(Settings);
            Log.Info($"Remembered {rule.UrlPattern} → {browser.Name}");
        }
    }

    private Settings LoadAndSync()
    {
        bool firstRun = !_store.Exists;
        var settings = _store.Load();
        bool changed = firstRun;

        if (settings.General.WeekendDays is null)
        {
            string? region = null;
            try { region = RegionInfo.CurrentRegion.TwoLetterISORegionName; } catch (ArgumentException) { }
            settings.General.WeekendDays = [.. Weekend.ForRegion(region)];
            changed = true;
        }

        changed |= BrowserDetector.Merge(settings.Browsers, BrowserDetector.Detect());

        if (changed)
            _store.Save(settings);
        return settings;
    }

    private void CreateTray()
    {
        try
        {
            _tray = new TrayIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Swivurl.ico"), "Swivurl");
            _tray.OpenRequested += () => Handle(new LaunchRequest());
            _tray.ExitRequested += Exit;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Log.Error("Tray icon unavailable", ex);
        }
    }
}
