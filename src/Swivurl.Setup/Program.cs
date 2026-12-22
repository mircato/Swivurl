using System.Diagnostics;
using System.Reflection;
using Swivurl.Core.Diagnostics;
using Swivurl.Core.Platform;
using static Swivurl.Core.Platform.NativeDialog;

namespace Swivurl.Setup;

/// <summary>
/// SwivurlSetup.exe: one file with the published app embedded as a zip. Installs for the current user
/// only (no administrator prompt), upgrades in place, and starts Swivurl when done.
///   SwivurlSetup.exe            the setup window (Swivurl's own WinUI, unpacked to a temporary folder);
///                               the old message-box flow if that window cannot start
///   SwivurlSetup.exe --quiet    install without any dialog (for winget and scripts)
///   SwivurlSetup.exe --update   started by Swivurl's updater: no question, errors are shown, and
///                               Swivurl is started again (with its settings open) either way
/// </summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        Log.Component = "setup";
        bool quiet = args.Any(a => a.Equals("--quiet", StringComparison.OrdinalIgnoreCase) || a.Equals("/S", StringComparison.OrdinalIgnoreCase));
        bool update = !quiet && args.Any(a => a.Equals("--update", StringComparison.OrdinalIgnoreCase));
        string version = typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "?";

        using var payload = typeof(Program).Assembly.GetManifestResourceStream("payload.zip");
        if (payload is null)
        {
            if (!quiet) Error("This setup was built without the program files.");
            return 2;
        }

        // In the language chosen in Swivurl when it is already set up here, else in Windows'.
        if (Swivurl.Core.Storage.SettingsStore.Default.Exists)
            NativeDialog.Language = Swivurl.Core.Storage.SettingsStore.Default.Load().Appearance.Language;

        if (!quiet && !update && RunSetupWindow(payload) is { } windowResult)
            return windowResult;
        payload.Position = 0;

        var installer = Installer.ForCurrentUser();
        bool upgrade = installer.IsInstalled;
        if (!quiet && !update && !Confirm(upgrade
                ? T($"Update Swivurl to version {version}?\n\nYour settings and rules stay as they are.",
                    $"تحديث Swivurl إلى الإصدار {version}؟\n\nستبقى إعداداتك وقواعدك كما هي.")
                : T($"Install Swivurl {version}?\n\nIt is installed for you only, in:\n{installer.InstallDir}\n\nNo administrator rights are needed.",
                    $"تثبيت Swivurl {version}؟\n\nسيُثبَّت لك وحدك في:\n{installer.InstallDir}\n\nلا يحتاج صلاحيات المسؤول.")))
            return 1;

        try
        {
            Log.Info($"{(upgrade ? "Updating" : "Installing")} {version} into {installer.InstallDir}");
            installer.StopRunningCopies(TimeSpan.FromSeconds(5));
            installer.InstallFiles(payload);
            installer.CreateShortcut();
            installer.WriteUninstallEntry(version);
            // Lists Swivurl among the browsers Windows offers; it does not make it the default.
            if (!Swivurl.Core.Storage.AppPaths.IsRedirected)
                BrowserRegistration.Register(installer.LauncherPath);
            Log.Info("Setup finished");
        }
        catch (Exception ex)
        {
            Log.Error("Setup failed", ex);
            string reason = SystemErrors.Describe(ex);
            string message = T($"Swivurl could not be installed.\n\n{reason}", $"تعذر تثبيت Swivurl.\n\n{reason}");
            if (update) ShowUpdateError(payload, message);
            else if (!quiet) Error(message); // the setup window did not run, so neither would a message window
            if (update) StartApp(installer, "--settings about"); // the updater closed it; bring back whatever is there
            return 3;
        }

        // The ready screen offers "Set as default browser"; Windows requires the user to confirm that.
        // After an update the settings open instead, where About shows the new version.
        if (!quiet)
            StartApp(installer, update ? "--settings about" : "");
        return 0;
    }

    /// <summary>
    /// Unpacks the program to a temporary folder and runs its setup window from there. Returns the window's
    /// result (installed, cancelled, failed), or null if the window could not run, so the caller falls back.
    /// </summary>
    private static int? RunSetupWindow(Stream payload)
    {
        return WithUnpackedApp<int?>(payload, app =>
        {
            using var process = Process.Start(new ProcessStartInfo(app, "--setup")
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(app),
            });
            if (process is null)
                return null;
            process.WaitForExit();
            int code = process.ExitCode;
            Log.Info($"Setup window exited with {code}");
            return code is 0 or 1 or 3 ? code : null; // anything else is a crash: use the dialogs instead
        });
    }

    /// <summary>
    /// In the look of the app, from this setup's own copy of it: the installed one may be half replaced.
    /// When it cannot be unpacked (a full disk, say), a Windows dialog.
    /// </summary>
    private static void ShowUpdateError(Stream payload, string message)
    {
        payload.Position = 0;
        bool shown = WithUnpackedApp(payload, app =>
        {
            AppDialog.Show(app, AppDialog.Error, message);
            return true;
        });
        if (!shown)
            Error(message);
    }

    /// <summary>Runs <paramref name="use"/> with the app unpacked into a temporary folder; default when that failed.</summary>
    private static TResult? WithUnpackedApp<TResult>(Stream payload, Func<string, TResult> use)
    {
        string temp = Path.Combine(Path.GetTempPath(), "SwivurlSetup-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            System.IO.Compression.ZipFile.ExtractToDirectory(payload, temp);
            return use(Path.Combine(temp, Installer.AppExe));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.ComponentModel.Win32Exception)
        {
            Log.Error("The unpacked program could not start", ex);
            return default;
        }
        finally
        {
            for (int i = 0; i < 20 && Directory.Exists(temp); i++)
            {
                try { Directory.Delete(temp, recursive: true); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Thread.Sleep(250); }
            }
        }
    }

    private static void StartApp(Installer installer, string arguments)
    {
        if (!File.Exists(installer.AppPath))
            return;
        try { Process.Start(new ProcessStartInfo(installer.AppPath, arguments) { UseShellExecute = false, WorkingDirectory = installer.InstallDir })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception ex) { Log.Error("Could not start Swivurl after setup", ex); }
    }
}
