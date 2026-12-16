using System.Diagnostics;
using System.Reflection;
using Swivurl.Core.Diagnostics;
using Swivurl.Core.Platform;
using static Swivurl.Core.Platform.NativeDialog;

namespace Swivurl.Setup;

/// <summary>
/// SwivurlSetup.exe: one file with the published app embedded as a zip. Installs for the current user
/// only (no administrator prompt), upgrades in place, and starts Swivurl when done.
///   SwivurlSetup.exe            ask, install, start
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
            if (!quiet) Error(T($"Swivurl could not be installed.\n\n{ex.Message}", $"تعذر تثبيت Swivurl.\n\n{ex.Message}"));
            if (update) StartApp(installer, "--settings about"); // the updater closed it; bring back whatever is there
            return 3;
        }

        // The ready screen offers "Set as default browser"; Windows requires the user to confirm that.
        // After an update the settings open instead, where About shows the new version.
        if (!quiet)
            StartApp(installer, update ? "--settings about" : "");
        return 0;
    }

    private static void StartApp(Installer installer, string arguments)
    {
        if (!File.Exists(installer.AppPath))
            return;
        try { Process.Start(new ProcessStartInfo(installer.AppPath, arguments) { UseShellExecute = false, WorkingDirectory = installer.InstallDir })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception ex) { Log.Error("Could not start Swivurl after setup", ex); }
    }
}
