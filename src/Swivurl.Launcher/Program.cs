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
    private static readonly string AppPath = Path.Combine(AppContext.BaseDirectory, AppExeName);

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
            AppDialog.Show(AppPath, AppDialog.Error, NativeDialog.T("Swivurl could not open this link.", "تعذّر على Swivurl فتح هذا الرابط.") + Details(SystemErrors.Describe(ex)));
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
        NativeDialog.Language = settings.Appearance.Language;
        string? original = url;
        if (settings.General.ExpandShortLinks && ShortLinkExpander.IsShortLink(url))
        {
            using var expander = new ShortLinkExpander();
            url = expander.ExpandAsync(url!, TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
            Log.Info(url == original ? "Short link left as is" : "Short link expanded");
        }

        var context = RouteContext.Create(source, settings.General.WeekendDays);
        var plan = RoutePlanner.Plan(url, context, settings);
        // Never the link itself: the log is attached to bug reports, and links carry tokens and meeting passwords.
        Log.Info($"Link from {source ?? "unknown"}: {plan.Action}{(plan.Rule is null ? "" : $" by rule \"{plan.Rule.Name}\"")}");

        var executor = new RouteExecutor(settings, HistoryStore.Default);
        BrowserEntry? failed = null;
        if (plan.Action != RouteAction.ShowPicker && executor.TryExecute(plan, source))
            return 0;
        if (plan.Action == RouteAction.OpenInBrowser)
            failed = plan.Browser;

        // A rewrite pointed at an app that is not installed (zoommtg:, msteams:): the web link still works.
        if (plan.Action == RouteAction.OpenExternal)
        {
            Log.Warn("The rewritten link could not be opened; using the original link");
            plan = RoutePlanner.Plan(url, context, settings, applyRewrites: false);
            if (plan.Action != RouteAction.ShowPicker && executor.TryExecute(plan, source))
                return 0;
            if (plan.Action == RouteAction.OpenInBrowser)
                failed = plan.Browser;
        }

        var request = new LaunchRequest
        {
            Url = string.IsNullOrEmpty(plan.Url) ? null : plan.Url,
            OriginalUrl = original,
            Changes = plan.Changes | (url != original ? LinkChanges.Expanded : LinkChanges.None),
            SourceApp = source,
            SuggestedBrowserId = plan.Browser == failed ? null : plan.Browser?.Id,
            SuggestedPrivate = plan.OpenPrivate,
        };

        Foreground.AllowAnyProcess();
        if (PipeChannel.TrySend(request))
            return 0;

        if (TryStartApp(request))
            return 0;

        return OpenFallback(plan, settings, executor, source, failed) ? 0 : 1;
    }

    /// <summary>Started from Settings → Apps → Installed apps (the uninstall entry points here).</summary>
    private static int Uninstall(bool quiet)
    {
        var installer = Installer.ForCurrentUser();
        // In the language chosen in Swivurl, like every other message (Load never throws: defaults if unreadable).
        NativeDialog.Language = SettingsStore.Default.Load().Appearance.Language;
        if (!quiet && !AppDialog.Show(AppPath, AppDialog.Uninstall, NativeDialog.T(
                "Uninstall Swivurl?\n\nLinks will open in another browser again. Your settings are kept, in case you reinstall.",
                "هل تريد إلغاء تثبيت Swivurl؟\n\nستُفتح الروابط من جديد في متصفح آخر. ستبقى إعداداتك في حال أعدت التثبيت.")))
            return 1;

        Log.Info("Uninstalling");
        installer.StopRunningCopies(TimeSpan.FromSeconds(5));
        if (!AppPaths.IsRedirected)
        {
            BrowserRegistration.Unregister();
            StartupRegistration.ForCurrentUser().Set(false, installer.AppPath);
        }
        installer.RemoveEntries();

        if (!quiet)
            // The files are still there: the window runs from the folder, which goes last.
            AppDialog.Show(AppPath, AppDialog.Info, NativeDialog.T(
                "Swivurl was uninstalled.\n\nChoose another default browser in Windows Settings if it asks.",
                "تم إلغاء تثبيت Swivurl.\n\nاختر متصفحًا افتراضيًا آخر من إعدادات Windows إذا طُلب منك."));

        // Last, right before exiting: this program runs from the folder, which cannot go while it is open.
        installer.ScheduleFolderRemoval();
        return 0;
    }

    private static bool TryStartApp(LaunchRequest request)
    {
        if (!File.Exists(AppPath))
        {
            Log.Warn($"{AppExeName} not found next to the launcher");
            return false;
        }

        var psi = new ProcessStartInfo(AppPath) { UseShellExecute = false, WorkingDirectory = AppContext.BaseDirectory };
        if (request.Url is not null)
        {
            psi.ArgumentList.Add("--open");
            psi.ArgumentList.Add(request.Url);
        }
        if (request.OriginalUrl is not null && request.OriginalUrl != request.Url)
        {
            psi.ArgumentList.Add("--original");
            psi.ArgumentList.Add(request.OriginalUrl);
        }
        if (request.Changes != LinkChanges.None)
        {
            psi.ArgumentList.Add("--changes");
            psi.ArgumentList.Add(((int)request.Changes).ToString(System.Globalization.CultureInfo.InvariantCulture));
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
            using var app = Process.Start(psi);
            return app is not null && AppTookOver(app);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Error("Could not start the Swivurl app", ex);
            return false;
        }
    }

    /// <summary>
    /// Started is not the same as working: an app that dies while starting (a missing runtime file) would
    /// take the link with it. Wait until it is listening, or until it exits: a second copy hands the link to
    /// the first one and exits with 0, a failure exits otherwise and the link goes to a browser instead.
    /// </summary>
    private static bool AppTookOver(Process app)
    {
        string pipe = PipeChannel.PipeName;
        var deadline = Stopwatch.StartNew();
        while (deadline.Elapsed < TimeSpan.FromSeconds(10))
        {
            if (app.WaitForExit(100))
            {
                if (app.ExitCode == 0)
                    return true;
                Log.Warn($"The Swivurl app exited with code {app.ExitCode} while starting");
                return false;
            }
            if (PipeIsListening(pipe))
                return true;
        }
        Log.Warn("The Swivurl app is slow to start; leaving the link with it");
        return true;
    }

    /// <summary>Lists the pipe instead of opening it: opening would use up a connection the app is waiting on.</summary>
    private static bool PipeIsListening(string name)
    {
        try { return Directory.EnumerateFiles(@"\\.\pipe\", name).Any(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }

    /// <summary>The app could not be reached: open the link in a browser rather than lose it.</summary>
    private static bool OpenFallback(RoutePlan plan, Settings settings, RouteExecutor executor, string? source, BrowserEntry? failed)
    {
        if (!plan.IsBrowsable)
        {
            ShowError(NativeDialog.T("Swivurl is not running and could not be started.", "Swivurl لا يعمل وتعذّر تشغيله."));
            return false;
        }

        // Each candidate once, best first, skipping the browser that already failed for this link.
        var candidates = new List<BrowserEntry>();
        void Add(BrowserEntry? b)
        {
            if (b is not null && b != failed && !string.IsNullOrEmpty(b.ExecutablePath) &&
                !candidates.Any(c => string.Equals(c.ExecutablePath, b.ExecutablePath, StringComparison.OrdinalIgnoreCase) && c.Profile == b.Profile))
                candidates.Add(b);
        }
        Add(plan.Browser);
        Add(settings.Browsers.FirstOrDefault(b => b.Id == settings.FallbackBrowserId && b.IsInstalled));
        foreach (var b in settings.Browsers.Where(b => b.IsInstalled && !b.Hidden)) Add(b);
        if (candidates.Count == 0)
            foreach (var b in BrowserDetector.Detect()) Add(b);

        if (candidates.Count == 0)
        {
            ShowError(NativeDialog.T("Swivurl could not find any browser to open this link.", "لم يجد Swivurl أي متصفح لفتح هذا الرابط."));
            return false;
        }

        Exception? last = null;
        foreach (var browser in candidates)
        {
            Log.Warn($"Falling back to {browser.Name}");
            try
            {
                executor.OpenInBrowser(browser, plan.Url, plan.OpenPrivate, source);
                return true;
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or ArgumentException)
            {
                Log.Error($"Fallback browser {browser.Name} failed", ex);
                last = ex;
            }
        }
        ShowError(NativeDialog.T("Swivurl could not open this link in any browser.", "تعذّر على Swivurl فتح هذا الرابط في أي متصفح.") + Details(last is null ? null : SystemErrors.Describe(last)));
        return false;
    }

    /// <summary>A Windows dialog, not the app's: these are shown exactly when the app could not be started.</summary>
    private static void ShowError(string message) => NativeDialog.Error(message);

    /// <summary>
    /// The system's own message comes in Windows' language, so it goes under a label rather than
    /// inside the sentence, and the log keeps it for a bug report.
    /// </summary>
    private static string Details(string? systemMessage) =>
        string.IsNullOrWhiteSpace(systemMessage) ? "" : "\n\n" + NativeDialog.T("Details: ", "التفاصيل: ") + systemMessage;
}
