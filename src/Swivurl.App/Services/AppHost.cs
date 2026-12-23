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
using Swivurl.Core.Updates;

namespace Swivurl.App.Services;

/// <summary>Owns the app's long-lived pieces: settings, the pipe server, the tray icon and the windows.</summary>
public sealed class AppHost(DispatcherQueue dispatcher)
{
    private readonly SettingsStore _store = SettingsStore.Default;
    private readonly CancellationTokenSource _shutdown = new();
    private PickerWindow? _picker;
    private SettingsWindow? _settingsWindow;
    private TrayIcon? _tray;
    private ClipboardWatcher? _clipboard;
    private Views.ClipboardToast? _toast;
    private DateTime _settingsStamp;

    /// <summary>Links that arrived while the picker was already asking about another one, oldest first.</summary>
    private readonly List<LaunchRequest> _waiting = [];

    /// <summary>
    /// The one in-memory copy, shared by the picker and the settings window. It is replaced only when
    /// the file was changed by someone else (a text editor, another machine via roaming).
    /// </summary>
    public Settings Settings { get; private set; } = new();

    public HistoryStore History { get; } = HistoryStore.Default;

    /// <summary>A newer release found by the last check, or null.</summary>
    public UpdateInfo? AvailableUpdate { get; private set; }

    /// <summary>When the last check finished without an error (local time), or null.</summary>
    public DateTime? LastUpdateCheck { get; private set; }

    public static Version CurrentVersion =>
        typeof(AppHost).Assembly.GetName().Version is { } v ? new Version(v.Major, v.Minor, Math.Max(v.Build, 0)) : new Version(0, 0, 0);

    public static string LauncherPath => Path.Combine(AppContext.BaseDirectory, "Swivurl.exe");
    public static string AppPath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Swivurl.App.exe");

    public void Start(LaunchRequest initial)
    {
        Settings = LoadAndSync();
        Strings.Apply(Settings.Appearance.Language);

        _picker = new PickerWindow(this);
        SetTrayEnabled(Settings.General.KeepRunningInTray);

        _ = Task.Run(() => PipeChannel.ServeAsync(
            request => !_shutdown.IsCancellationRequested && dispatcher.TryEnqueue(() => Handle(request)), _shutdown.Token));

        _ = Task.Run(UpdateLoopAsync);
        StartClipboardWatcher();

        Log.Info($"App started; initial link: {(initial.Url is null ? "none" : "yes")}, command: {initial.Command ?? "none"}");
        Handle(initial);

        // After the first picker (whose own icons load first), while nothing else is happening: the next
        // picker then shows every browser's icon at once.
        dispatcher.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,
            () => IconCache.Warm(Settings.Browsers.Where(b => b.IsInstalled && !b.Hidden).Select(b => b.ExecutablePath)));
    }

    public void Handle(LaunchRequest request)
    {
        ReloadIfChangedOnDisk();

        switch (request.Command)
        {
            case LaunchRequest.TrayCommand:
                // Started with Windows: stay in the tray. Without one, staying would only leave an
                // invisible copy running, so close (an older setting may still have this combination).
                if (!Settings.General.KeepRunningInTray && _settingsWindow is null && _picker?.CurrentLink is null)
                    Exit();
                return;
            case LaunchRequest.SettingsCommand:
                OpenSettings(request.Page);
                return;
            case LaunchRequest.ExitCommand:
                Exit();
                return;
        }
        // Never replace a link the user is still choosing for: the new one waits its turn.
        if (request.Url is not null && _picker!.CurrentLink is not null)
        {
            _waiting.Add(request);
            Log.Info($"Link queued behind the one on screen ({_waiting.Count} waiting)");
            _picker.ShowWaiting(_waiting.Count);
            return;
        }
        _picker!.Present(request, Settings);
        _picker.ShowWaiting(_waiting.Count);
    }

    /// <summary>Shows the next waiting link, if any. Returns false when there was none.</summary>
    private bool PresentNext()
    {
        if (_waiting.Count == 0)
            return false;
        var next = _waiting[0];
        _waiting.RemoveAt(0);
        Handle(next);
        return true;
    }

    public void SaveSettings()
    {
        // The file existed but could not be read: what is in memory are defaults, not the user's settings.
        // Keep a copy of the file before writing over it; if even that fails, do not write at all.
        if (_store.LastLoadFailed && _store.Exists && !_store.TryBackup("unreadable"))
        {
            Log.Warn("Settings not saved: the existing file could not be read or backed up");
            return;
        }
        // Serialize here (the settings belong to this thread), write in the background: toggles and text
        // boxes save on every change, and a write-through disk write must not stall the window. Changes
        // made in quick succession are written once, with the latest state.
        string json = SettingsStore.Snapshot(Settings);
        lock (_saveLock)
        {
            _pendingSave = json;
            if (_saver is { IsCompleted: false })
                return;
            _saver = Task.Run(WritePendingAsync);
        }
    }

    private readonly object _saveLock = new();
    private string? _pendingSave;
    private Task? _saver;

    private async Task WritePendingAsync()
    {
        await Task.Delay(150).ConfigureAwait(false);
        int failures = 0;
        while (true)
        {
            string? json;
            lock (_saveLock)
            {
                json = _pendingSave;
                _pendingSave = null;
                if (json is null)
                {
                    _saver = null;
                    return;
                }
            }
            try
            {
                _store.SaveSerialized(json);
                lock (_saveLock)
                    _settingsStamp = SettingsStamp();
                if (failures > 0)
                    dispatcher.TryEnqueue(() => _settingsWindow?.Notify(Strings.SavedAfterAll));
                failures = 0;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Usually another program has the file open for a moment (a sync client, an editor):
                // keep the change and try again, for about a minute, instead of losing it.
                if (failures++ == 0)
                {
                    Log.Error("Could not save settings", ex);
                    dispatcher.TryEnqueue(() => _settingsWindow?.Notify(Strings.SaveFailed, Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error));
                }
                if (failures > 30)
                {
                    Log.Warn("Gave up saving settings after repeated failures");
                    failures = 0;
                    continue;
                }
                lock (_saveLock)
                    _pendingSave ??= json; // a newer change, if any, replaces this one
                // While the app is closing, FlushSaves waits a few seconds: retry quickly in that time
                // instead of sleeping through it and exiting with the change unsaved.
                if (!_shutdown.IsCancellationRequested)
                {
                    try { await Task.Delay(2000, _shutdown.Token).ConfigureAwait(false); }
                    catch (OperationCanceledException) { }
                }
                else
                {
                    await Task.Delay(100).ConfigureAwait(false);
                }
            }
        }
    }

    /// <summary>Waits for a pending save, so nothing is lost when the app exits right after a change.</summary>
    private void FlushSaves()
    {
        Task? saver;
        lock (_saveLock)
            saver = _saver;
        try { saver?.Wait(TimeSpan.FromSeconds(3)); }
        catch (AggregateException ex) { Log.Error("Saving settings on exit failed", ex); }
    }

    private bool SavePending
    {
        get { lock (_saveLock) return _pendingSave is not null || _saver is { IsCompleted: false }; }
    }

    public void OpenSettings(string? page = null)
    {
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(this, page);
            _settingsWindow.Closed += (_, _) =>
            {
                _settingsWindow = null;
                if (_picker!.IsShowing || PresentNext())
                    return;
                if (!Settings.General.KeepRunningInTray)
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
        if (_tray is not null)
            _tray.UpdateLabel = AvailableUpdate is null ? null : Strings.TrayUpdate(AvailableUpdate.Version);
        _settingsWindow?.Rebuild();
    }

    /// <summary>
    /// Settings replaced as a whole (an import, or the file changed by another copy): the tray, the
    /// startup entry and the language follow them, not only the pages.
    /// </summary>
    public void ApplyWholeSettings()
    {
        SetTrayEnabled(Settings.General.KeepRunningInTray);
        SyncStartupEntry(Settings);
        _settingsWindow?.ApplyAppearance();
        ApplyLanguage();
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
        if (AppPaths.IsRedirected)
        {
            Log.Info("Test data folder in use: not registering this copy as a browser");
            return null;
        }
        try
        {
            BrowserRegistration.Register(LauncherPath);
            Process.Start(new ProcessStartInfo(BrowserRegistration.DefaultAppsSettingsUri) { UseShellExecute = true })?.Dispose();
            return null;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.ComponentModel.Win32Exception)
        {
            Log.Error("Registering as a browser failed", ex);
            return Strings.Reason(ex);
        }
    }

    public void Open(BrowserEntry browser, string url, bool openPrivate, bool remember, string? sourceApp)
    {
        new RouteExecutor(Settings, History).OpenInBrowser(browser, url, openPrivate, sourceApp);

        // The site inside a Safe Links link, not Microsoft's scanner: that is what the user saw and chose for.
        if (remember)
            RememberChoice(Settings.General.UnwrapRedirects ? RedirectUnwrapper.Target(url) : url, browser, openPrivate);

        _picker!.Dismiss();
        if (!PresentNext())
            ExitIfNothingOpen();
    }

    /// <summary>Picker was closed without choosing.</summary>
    public void Cancelled()
    {
        if (!PresentNext())
            ExitIfNothingOpen();
    }

    /// <summary>The picker's settings button: the link on screen waits until the settings window closes.</summary>
    public void OpenSettingsFromPicker(LaunchRequest current)
    {
        if (current.Url is not null)
            _waiting.Insert(0, current);
        _picker!.Dismiss();
        OpenSettings();
    }

    private void ExitIfNothingOpen()
    {
        if (!Settings.General.KeepRunningInTray && _settingsWindow is null)
            Exit();
    }

    public void Exit()
    {
        _shutdown.Cancel();
        FlushSaves();
        _tray?.Dispose();
        _tray = null;
        _clipboard?.Dispose();
        _clipboard = null;
        _toast?.Hide();
        _settingsWindow?.Close();
        Log.Info("App exiting");
        Application.Current.Exit();
    }

    // ---------------- copied links ----------------

    /// <summary>
    /// Always listening, but the clipboard is only read while the setting is on, so turning it on or off
    /// needs no restart.
    /// </summary>
    private void StartClipboardWatcher()
    {
        try
        {
            _clipboard = new ClipboardWatcher { IsEnabled = () => Settings.General.OfferCopiedLinks && !_shutdown.IsCancellationRequested };
            _clipboard.TextCopied += OnTextCopied;
        }
        catch (Exception ex)
        {
            Log.Error("Clipboard watching unavailable", ex);
        }
    }

    private void OnTextCopied(string text, string? sourceApp)
    {
        ReloadIfChangedOnDisk();
        if (!Settings.General.OfferCopiedLinks || CopiedLink.Find(text) is not { } url)
            return;
        // Copied from the picker on screen (by keyboard in another app, say): it is already being asked about.
        if (_picker?.CurrentLink == url)
            return;
        if (!Settings.General.OfferCopiedLinksFromBrowsers && CopiedLink.IsFromBrowser(sourceApp, Settings.Browsers))
            return;
        Log.Info($"Link copied in {sourceApp ?? "unknown"}; offering to open it");
        _toast ??= new Views.ClipboardToast(this);
        _toast.Show(url, sourceApp, Settings);
    }

    /// <summary>A browser chosen in the copied-link strip. False when it could not be started.</summary>
    public bool OpenCopied(BrowserEntry browser, string url, bool openPrivate, string? sourceApp)
    {
        // As a click would: the real site inside a redirect, tracking removed. Not rewritten: the user
        // picked a browser, not a meeting app.
        var plan = RoutePlanner.Plan(url, RouteContext.Create(sourceApp, Settings.General.WeekendDays), Settings, applyRewrites: false);
        string link = plan.IsWebUrl ? plan.Url : url;
        try
        {
            new RouteExecutor(Settings, History).OpenInBrowser(browser, link, openPrivate, sourceApp);
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or ArgumentException or InvalidOperationException)
        {
            Log.Error($"Could not open {browser.Name} from the copied-link strip", ex);
            return false;
        }
    }

    /// <summary>The strip's "More choices": the full picker, as if the link had been clicked.</summary>
    public void OpenCopiedInPicker(string url, string? sourceApp)
    {
        var plan = RoutePlanner.Plan(url, RouteContext.Create(sourceApp, Settings.General.WeekendDays), Settings, applyRewrites: false);
        Handle(new LaunchRequest
        {
            Url = plan.IsWebUrl ? plan.Url : url,
            OriginalUrl = url,
            Changes = plan.Changes,
            SourceApp = sourceApp,
            SuggestedBrowserId = plan.Browser?.Id,
            SuggestedPrivate = plan.OpenPrivate,
        });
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
        lock (_saveLock)
            if (SavePending || SettingsStamp() == _settingsStamp)
                return; // our own write in flight is not someone else's change
        Log.Info("Settings changed on disk; reloading");
        var loaded = _store.Load();
        if (_store.LastLoadFailed)
            return; // keep what we have and try again with the next link
        Settings = loaded;
        _settingsStamp = SettingsStamp();
        ApplyWholeSettings();
    }

    private static DateTime SettingsStamp() =>
        File.Exists(AppPaths.SettingsFile) ? File.GetLastWriteTimeUtc(AppPaths.SettingsFile) : default;

    private Settings LoadAndSync()
    {
        bool firstRun = !_store.Exists;
        var settings = _store.Load();
        for (int attempt = 0; _store.LastLoadFailed && attempt < 5; attempt++)
        {
            Thread.Sleep(200); // another program (antivirus, sync client) may hold the file for a moment
            settings = _store.Load();
        }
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
        if (_store.LastLoadFailed)
            _settingsStamp = default; // unreadable: reload at the next link instead of saving defaults over it
        else if (changed)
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
            if (settings.General.LaunchAtStartup && startup.IsDisabledByUser())
            {
                // Turned off in Task Manager: that is the user's answer, so the setting follows it.
                settings.General.LaunchAtStartup = false;
                Log.Info("Start with Windows was turned off in Task Manager");
            }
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
            return Strings.Reason(ex);
        }
    }

    // ---------------- updates ----------------

    /// <summary>Checks shortly after start and then once a day, while "check for updates" is on.</summary>
    private async Task UpdateLoopAsync()
    {
        if (!UpdateChecker.IsAvailable)
            return;
        try
        {
            // Once a day, counted across restarts: without the tray Swivurl starts for every link, and
            // checking each time would also run into GitHub's limit on anonymous requests.
            var day = TimeSpan.FromHours(24);
            var sinceLast = LastUpToDateCheck() is { } last ? DateTime.UtcNow - last : day;
            var wait = sinceLast >= day ? TimeSpan.FromSeconds(20) : day - sinceLast;
            while (true)
            {
                await Task.Delay(wait, _shutdown.Token).ConfigureAwait(false);
                _backgroundCheckFailed = false;
                if (Settings.General.CheckForUpdates)
                    await CheckForUpdatesAsync(background: true).ConfigureAwait(false);
                // Offline at start (or GitHub not answering): try again in an hour, not tomorrow.
                wait = _backgroundCheckFailed ? TimeSpan.FromHours(1) : day;
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>
    /// Looks for a newer release. A background check logs failures; one the user asked for throws them,
    /// so the page can say what went wrong. <paramref name="redraw"/> false leaves redrawing the About page
    /// to the caller (its Check now button redraws once its "Checking" state has shown).
    /// </summary>
    private volatile bool _backgroundCheckFailed;

    public async Task<UpdateInfo?> CheckForUpdatesAsync(bool background = false, bool redraw = true)
    {
        using var checker = new UpdateChecker(CurrentVersion) { FeedCachePath = Path.Combine(AppPaths.LocalDir, "update-feed.json") };
        try
        {
            var found = await checker.CheckAsync(_shutdown.Token).ConfigureAwait(false);
            Log.Info(found is null ? "Update check: up to date" : $"Update check: {found.Version} is available");
            if (found is null)
                RecordUpToDateCheck(); // a found update is looked for again next start, so it is offered again
            RunOnUi(() => SetUpdate(found, announce: background, redraw));
            return found;
        }
        catch (Exception ex) when (background && ex is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
        {
            Log.Warn($"Update check failed: {ex.Message}");
            _backgroundCheckFailed = true;
            return null;
        }
    }

    private static string LastCheckFile => Path.Combine(AppPaths.LocalDir, "last-update-check");

    /// <summary>When the last check found nothing newer (UTC), from any earlier run.</summary>
    public static DateTime? LastUpToDateCheck()
    {
        try
        {
            return File.Exists(LastCheckFile) && DateTime.TryParse(File.ReadAllText(LastCheckFile), System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var at) && at <= DateTime.UtcNow
                ? at : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static void RecordUpToDateCheck()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.LocalDir);
            File.WriteAllText(LastCheckFile, DateTime.UtcNow.ToString("O"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not record the update check: {ex.Message}");
        }
    }

    private void SetUpdate(UpdateInfo? update, bool announce, bool redraw = true)
    {
        LastUpdateCheck = DateTime.Now;
        bool isNew = update is not null && update.Version != AvailableUpdate?.Version;
        AvailableUpdate = update;
        if (_tray is not null)
        {
            _tray.UpdateLabel = update is null ? null : Strings.TrayUpdate(update.Version);
            if (isNew && announce)
                _tray.ShowBalloon(Strings.UpdateBalloonTitle(update!.Version), Strings.UpdateBalloonText);
        }
        // Only the status card: rebuilding the page would replay the toggles' switch-on animation.
        if (redraw && _settingsWindow?.CurrentPage == "about")
            Preferences.AboutPage.RedrawUpdateStatus?.Invoke();
    }

    /// <summary>Downloads the setup, starts it in update mode and exits; the setup starts Swivurl again.</summary>
    public Task InstallUpdateAsync(UpdateInfo update, IProgress<double>? progress)
    {
        // One download at a time: a second click (or a redrawn About page) joins the one running.
        if (_installing is { IsCompleted: false } running)
            return running;
        return _installing = InstallOnceAsync(update, progress);
    }

    private Task? _installing;

    private async Task InstallOnceAsync(UpdateInfo update, IProgress<double>? progress)
    {
        using var checker = new UpdateChecker(CurrentVersion);
        string setup = await checker.DownloadAsync(update, progress, _shutdown.Token);
        Log.Info($"Starting {setup} --update");
        Process.Start(new ProcessStartInfo(setup, "--update") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(setup)! })?.Dispose();
        Exit();
    }

    private void RunOnUi(Action action)
    {
        if (dispatcher.HasThreadAccess)
            action();
        else
            dispatcher.TryEnqueue(() => action());
    }

    /// <summary>Swivurl's own name and logo above its notifications. A nicety: without it they still appear.</summary>
    private static void SetNotificationIdentity(nint trayWindow)
    {
        if (AppPaths.IsRedirected)
            return; // a test copy leaves the real registry alone
        try
        {
            NotificationIdentity.Register(Microsoft.Win32.Registry.CurrentUser, Path.Combine(AppContext.BaseDirectory, "Assets", "Logo.png"));
            NotificationIdentity.ApplyTo(trayWindow);
        }
        catch (Exception ex) // whatever it is, it must not cost the user the tray icon
        {
            Log.Warn($"Notifications keep the name and logo Windows gives them: {ex.Message}");
        }
    }

    private void CreateTray()
    {
        try
        {
            _tray = new TrayIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Swivurl.ico"), "Swivurl", SetNotificationIdentity);
            _tray.OpenRequested += () => Handle(new LaunchRequest());
            _tray.SettingsRequested += () => OpenSettings();
            _tray.ExitRequested += Exit;
            _tray.UpdateRequested += () => OpenSettings("about");
            _tray.IsDark = () => WindowAppearance.IsDark(Settings.Appearance);
            _tray.UpdateLabel = AvailableUpdate is null ? null : Strings.TrayUpdate(AvailableUpdate.Version);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Log.Error("Tray icon unavailable", ex);
        }
    }
}
