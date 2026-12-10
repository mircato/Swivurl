using System.Diagnostics;
using System.Globalization;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Swivurl.App.Interop;
using Swivurl.App.Views;
using Swivurl.App.Preferences;
using Swivurl.Core.Diagnostics;
using Swivurl.Core.Ipc;
using Swivurl.Core.Launching;
using Swivurl.Core.Models;
using Swivurl.Core.Platform;
using Swivurl.Core.Routing;
using Swivurl.Core.Storage;

namespace Swivurl.App.Services;

/// <summary>Owns the app's long-lived pieces: settings, the pipe server, the tray icon and the windows.</summary>
public sealed class AppHost(DispatcherQueue dispatcher)
{
    private readonly SettingsStore _store = SettingsStore.Default;
    private readonly CancellationTokenSource _shutdown = new();
    private PickerWindow? _picker;
    private SettingsWindow? _settingsWindow;
    private TrayIcon? _tray;
    private DateTime _settingsStamp;

    /// <summary>
    /// The one in-memory copy, shared by the picker and the settings window. It is replaced only when
    /// the file was changed by someone else (a text editor, another machine via roaming).
    /// </summary>
    public Settings Settings { get; private set; } = new();

    public HistoryStore History { get; } = HistoryStore.Default;

    public static string LauncherPath => Path.Combine(AppContext.BaseDirectory, "Swivurl.exe");
    public static string AppPath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Swivurl.App.exe");

    public void Start(LaunchRequest initial)
    {
        Settings = LoadAndSync();
        Strings.Apply(Settings.Appearance.Language);

        _picker = new PickerWindow(this);
        SetTrayEnabled(Settings.General.KeepRunningInTray);

        _ = Task.Run(() => PipeChannel.ServeAsync(
            request => dispatcher.TryEnqueue(() => Handle(request)), _shutdown.Token));

        Log.Info($"App started; initial link: {(initial.Url is null ? "none" : "yes")}, command: {initial.Command ?? "none"}");
        Handle(initial);
    }

    public void Handle(LaunchRequest request)
    {
        ReloadIfChangedOnDisk();

        switch (request.Command)
        {
            case LaunchRequest.TrayCommand:
                return; // started with Windows: stay in the tray
            case LaunchRequest.SettingsCommand:
                OpenSettings();
                return;
            case LaunchRequest.ExitCommand:
                Exit();
                return;
        }
        _picker!.Present(request, Settings);
    }

    public void SaveSettings()
    {
        _store.Save(Settings);
        _settingsStamp = SettingsStamp();
    }

    public void OpenSettings(string? page = null)
    {
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(this, page);
            _settingsWindow.Closed += (_, _) =>
            {
                _settingsWindow = null;
                if (!Settings.General.KeepRunningInTray && !_picker!.IsShowing)
                    Exit();
            };
        }
        else if (page is not null)
        {
            _settingsWindow.ShowPage(page);
        }
        _settingsWindow.Activate();
        Win32.SetForegroundWindow(Microsoft.UI.Win32Interop.GetWindowFromWindowId(_settingsWindow.AppWindow.Id));
    }

    /// <summary>The language changed: menus, the picker and the settings window pick it up.</summary>
    public void ApplyLanguage()
    {
        Strings.Apply(Settings.Appearance.Language);
        _settingsWindow?.Rebuild();
    }

    public void SetTrayEnabled(bool enabled)
    {
        if (enabled && _tray is null)
            CreateTray();
        else if (!enabled && _tray is not null)
        {
            _tray.Dispose();
            _tray = null;
        }
    }

    /// <summary>Registers Swivurl with Windows and opens the Default apps page, where the user confirms.</summary>
    public static string? MakeDefault()
    {
        if (!File.Exists(LauncherPath))
            return Strings.LauncherMissing;
        try
        {
            BrowserRegistration.Register(LauncherPath);
            Process.Start(new ProcessStartInfo(BrowserRegistration.DefaultAppsSettingsUri) { UseShellExecute = true })?.Dispose();
            return null;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.ComponentModel.Win32Exception)
        {
            Log.Error("Registering as a browser failed", ex);
            return ex.Message;
        }
    }

    public void Open(BrowserEntry browser, string url, bool openPrivate, bool remember, string? sourceApp)
    {
        new RouteExecutor(Settings, History).OpenInBrowser(browser, url, openPrivate, sourceApp);

        if (remember)
            RememberChoice(url, browser, openPrivate);

        _picker!.Dismiss();
        ExitIfNothingOpen();
    }

    /// <summary>Picker was closed without choosing.</summary>
    public void Cancelled() => ExitIfNothingOpen();

    private void ExitIfNothingOpen()
    {
        if (!Settings.General.KeepRunningInTray && _settingsWindow is null)
            Exit();
    }

    public void Exit()
    {
        _shutdown.Cancel();
        _tray?.Dispose();
        _tray = null;
        _settingsWindow?.Close();
        Log.Info("App exiting");
        Application.Current.Exit();
    }

    private void RememberChoice(string url, BrowserEntry browser, bool openPrivate)
    {
        if (RememberedSites.Remember(Settings, url, browser, openPrivate) is { } rule)
        {
            SaveSettings();
            Log.Info($"Remembered {rule.UrlPattern} → {browser.Name}");
            if (_settingsWindow?.CurrentPage == "rules")
                _settingsWindow.Refresh();
        }
    }

    private void ReloadIfChangedOnDisk()
    {
        if (SettingsStamp() == _settingsStamp)
            return;
        Log.Info("Settings changed on disk; reloading");
        Settings = _store.Load();
        _settingsStamp = SettingsStamp();
        Strings.Apply(Settings.Appearance.Language);
        _settingsWindow?.Rebuild();
    }

    private static DateTime SettingsStamp() =>
        File.Exists(AppPaths.SettingsFile) ? File.GetLastWriteTimeUtc(AppPaths.SettingsFile) : default;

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
        SyncStartupEntry(settings);

        Settings = settings;
        if (changed)
            SaveSettings();
        else
            _settingsStamp = SettingsStamp();
        return settings;
    }

    /// <summary>Keeps the Run entry pointing at this copy of the app (it may have been moved or updated).</summary>
    private static void SyncStartupEntry(Settings settings)
    {
        if (AppPaths.IsRedirected)
            return; // test and capture runs must not touch the real Run key
        try
        {
            var startup = StartupRegistration.ForCurrentUser();
            if (startup.IsEnabled(AppPath) != settings.General.LaunchAtStartup)
                startup.Set(settings.General.LaunchAtStartup, AppPath);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            Log.Warn($"Could not update the startup entry: {ex.Message}");
        }
    }

    public static string? SetLaunchAtStartup(bool enabled)
    {
        if (AppPaths.IsRedirected)
            return null;
        try
        {
            StartupRegistration.ForCurrentUser().Set(enabled, AppPath);
            return null;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            Log.Error("Could not change the startup entry", ex);
            return ex.Message;
        }
    }

    private void CreateTray()
    {
        try
        {
            _tray = new TrayIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Swivurl.ico"), "Swivurl");
            _tray.OpenRequested += () => Handle(new LaunchRequest());
            _tray.SettingsRequested += () => OpenSettings();
            _tray.ExitRequested += Exit;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Log.Error("Tray icon unavailable", ex);
        }
    }
}
