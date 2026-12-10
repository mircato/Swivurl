using System.Diagnostics;
using System.Runtime.InteropServices;
using Swivurl.Core.Diagnostics;
using Swivurl.Core.Ipc;
using Swivurl.Core.Launching;
using Swivurl.Core.Models;
using Swivurl.Core.Platform;
using Swivurl.Core.Routing;
using Swivurl.Core.Storage;

namespace Swivurl.Launcher;

/// <summary>
/// The tiny executable Windows starts for every link. It decides in milliseconds and exits:
///   1. a rule matches       → open the browser directly, no UI loaded at all
///   2. otherwise            → hand the link to the running Swivurl app (named pipe)
///   3. app not running      → start it with the link
///   4. app missing / broken → open the fallback browser so the link is never lost
/// </summary>
internal static partial class Program
{
    private const string AppExeName = "Swivurl.App.exe";

    private static int Main(string[] args)
    {
        Log.Component = "launcher";
        try
        {
            return Run(args);
        }
        catch (Exception ex)
        {
            Log.Error("Launcher crashed", ex);
            ShowError($"Swivurl could not open this link.\n\n{ex.Message}");
            return 1;
        }
    }

    private static int Run(string[] args)
    {
        string launcherPath = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Swivurl.exe");

        if (args.Length > 0)
        {
            switch (args[0].ToLowerInvariant())
            {
                case "--register":
                    BrowserRegistration.Register(launcherPath);
                    return 0;
                case "--unregister":
                    BrowserRegistration.Unregister();
                    return 0;
                case "--uninstall":
                    return Uninstall(quiet: args.Contains("--quiet", StringComparer.OrdinalIgnoreCase));
            }
        }

        // Windows passes the link as one argument. Anything else on the command line is ignored.
        string? url = args.Length > 0 ? args[0] : null;
        string? source = url is null ? null : SourceAppDetector.Detect();

        var settings = SettingsStore.Default.Load();
        string? original = url;
        if (settings.General.ExpandShortLinks && ShortLinkExpander.IsShortLink(url))
        {
            using var expander = new ShortLinkExpander();
            url = expander.ExpandAsync(url!, TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
            Log.Info(url == original ? "Short link left as is" : "Short link expanded");
        }

        var plan = RoutePlanner.Plan(url, RouteContext.Create(source, settings.General.WeekendDays), settings);
        Log.Info($"Link from {source ?? "unknown"}: {plan.Action} ({string.Join(" | ", plan.Trace ?? [])})");

        var executor = new RouteExecutor(settings, HistoryStore.Default);
        if (plan.Action != RouteAction.ShowPicker && executor.TryExecute(plan, source))
            return 0;

        var request = new LaunchRequest
        {
            Url = string.IsNullOrEmpty(plan.Url) ? null : plan.Url,
            OriginalUrl = original,
            SourceApp = source,
            SuggestedBrowserId = plan.Browser?.Id,
            SuggestedPrivate = plan.OpenPrivate,
        };

        Foreground.AllowAnyProcess();
        if (PipeChannel.TrySend(request))
            return 0;

        if (TryStartApp(request))
            return 0;

        return OpenFallback(plan, settings, executor, source) ? 0 : 1;
    }

    /// <summary>Started from Settings → Apps → Installed apps (the uninstall entry points here).</summary>
    private static int Uninstall(bool quiet)
    {
        var installer = Installer.ForCurrentUser();
        if (!quiet && !NativeDialog.Confirm(NativeDialog.T(
                "Uninstall Swivurl?\n\nLinks will open in another browser again. Your settings are kept, in case you reinstall.",
                "هل تريد إلغاء تثبيت Swivurl؟\n\nستُفتح الروابط في متصفح آخر مرة أخرى. ستبقى إعداداتك في حال أعدت التثبيت.")))
            return 1;

        Log.Info("Uninstalling");
        installer.StopRunningCopies(TimeSpan.FromSeconds(5));
        if (!AppPaths.IsRedirected)
        {
            BrowserRegistration.Unregister();
            StartupRegistration.ForCurrentUser().Set(false, installer.AppPath);
        }
        installer.RemoveEntries();
        installer.ScheduleFolderRemoval();

        if (!quiet)
            NativeDialog.Info(NativeDialog.T(
                "Swivurl was uninstalled. Choose another default browser in Windows Settings if it asks.",
                "تم إلغاء تثبيت Swivurl. اختر متصفحًا افتراضيًا آخر من إعدادات Windows إذا طُلب منك."));
        return 0;
    }

    private static bool TryStartApp(LaunchRequest request)
    {
        string appPath = Path.Combine(AppContext.BaseDirectory, AppExeName);
        if (!File.Exists(appPath))
        {
            Log.Warn($"{AppExeName} not found next to the launcher");
            return false;
        }

        var psi = new ProcessStartInfo(appPath) { UseShellExecute = false, WorkingDirectory = AppContext.BaseDirectory };
        if (request.Url is not null)
        {
            psi.ArgumentList.Add("--open");
            psi.ArgumentList.Add(request.Url);
        }
        if (request.SourceApp is not null)
        {
            psi.ArgumentList.Add("--source");
            psi.ArgumentList.Add(request.SourceApp);
        }
        if (request.SuggestedBrowserId is not null)
        {
            psi.ArgumentList.Add("--suggest");
            psi.ArgumentList.Add(request.SuggestedBrowserId);
            if (request.SuggestedPrivate)
                psi.ArgumentList.Add("--private");
        }

        try
        {
            using var _ = Process.Start(psi);
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Error("Could not start the Swivurl app", ex);
            return false;
        }
    }

    private static bool OpenFallback(RoutePlan plan, Settings settings, RouteExecutor executor, string? source)
    {
        if (!plan.IsWebUrl)
        {
            ShowError("Swivurl is not running and could not be started.");
            return false;
        }

        var browser = plan.Browser
            ?? settings.Browsers.FirstOrDefault(b => b.Id == settings.FallbackBrowserId && b.IsInstalled)
            ?? settings.Browsers.FirstOrDefault(b => b.IsInstalled && !b.Hidden)
            ?? BrowserDetector.Detect().FirstOrDefault();

        if (browser is null)
        {
            ShowError("Swivurl could not find any browser to open this link.");
            return false;
        }

        Log.Warn($"Falling back to {browser.Name}");
        try
        {
            executor.OpenInBrowser(browser, plan.Url, plan.OpenPrivate, source);
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or ArgumentException)
        {
            Log.Error("Fallback browser failed", ex);
            ShowError($"Swivurl could not open {browser.Name}.\n\n{ex.Message}");
            return false;
        }
    }

    private static void ShowError(string message)
    {
        if (Environment.GetEnvironmentVariable("SWIVURL_NO_DIALOGS") == "1")
            return;
        MessageBoxW(0, message, "Swivurl", 0x10 /* MB_ICONERROR */);
    }

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MessageBoxW(nint hWnd, string text, string caption, uint type);
}
