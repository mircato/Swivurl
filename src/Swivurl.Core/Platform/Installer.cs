using System.Diagnostics;
using System.IO.Compression;
using Microsoft.Win32;
using Swivurl.Core.Diagnostics;

namespace Swivurl.Core.Platform;

/// <summary>
/// Per-user install: no administrator rights, nothing outside the user's profile and HKCU.
///   files      %LOCALAPPDATA%\Programs\Swivurl
///   shortcut   Start menu\Programs\Swivurl.lnk
///   uninstall  HKCU\...\Uninstall\Swivurl  (Settings → Apps → Installed apps)
/// Settings and history live elsewhere (%APPDATA%\Swivurl, %LOCALAPPDATA%\Swivurl) and survive
/// uninstalling and reinstalling.
/// </summary>
public sealed class Installer(string installDir, string startMenuDir, RegistryKey registryRoot)
{
    public const string UninstallKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Swivurl";
    public const string AppExe = "Swivurl.App.exe";
    public const string LauncherExe = "Swivurl.exe";

    /// <summary>Registry key used instead of HKCU's root while SWIVURL_DATA_DIR is set (tests).</summary>
    public const string SandboxRegistryPath = @"Software\SwivurlSandbox";

    /// <summary>
    /// The real per-user locations, or — while SWIVURL_DATA_DIR is set — a sandbox inside that folder and
    /// under <see cref="SandboxRegistryPath"/>, so setup and uninstall can be tested end to end.
    /// </summary>
    public static Installer ForCurrentUser() => Storage.AppPaths.IsRedirected
        ? new(Path.Combine(Storage.AppPaths.LocalDir, "Programs", "Swivurl"),
              Path.Combine(Storage.AppPaths.LocalDir, "StartMenu"),
              Registry.CurrentUser.CreateSubKey(SandboxRegistryPath))
        : new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Swivurl"),
              Environment.GetFolderPath(Environment.SpecialFolder.Programs),
              Registry.CurrentUser);

    public string InstallDir => installDir;
    public string AppPath => Path.Combine(installDir, AppExe);
    public string LauncherPath => Path.Combine(installDir, LauncherExe);
    public string ShortcutPath => Path.Combine(startMenuDir, "Swivurl.lnk");

    public bool IsInstalled
    {
        get
        {
            using var key = registryRoot.OpenSubKey(UninstallKeyPath);
            return key is not null && File.Exists(AppPath);
        }
    }

    /// <summary>
    /// Replaces the program files with the payload (a zip of the published app). Files from an older
    /// version that the new one no longer has are removed, so nothing stale is loaded.
    /// </summary>
    public void InstallFiles(Stream payloadZip)
    {
        string staging = installDir.TrimEnd('\\') + ".new";
        if (Directory.Exists(staging))
            Directory.Delete(staging, recursive: true);
        ZipFile.ExtractToDirectory(payloadZip, staging);

        if (!File.Exists(Path.Combine(staging, AppExe)) || !File.Exists(Path.Combine(staging, LauncherExe)))
        {
            Directory.Delete(staging, recursive: true);
            throw new InvalidDataException("The installer is damaged: the program files are missing from it.");
        }

        if (Directory.Exists(installDir))
            DeleteWithRetry(installDir);
        Directory.CreateDirectory(Path.GetDirectoryName(installDir)!);
        Directory.Move(staging, installDir);
    }

    public void CreateShortcut() =>
        ShellLink.Create(ShortcutPath, AppPath, description: "Choose which browser opens each link");

    public void WriteUninstallEntry(string version)
    {
        using var key = registryRoot.CreateSubKey(UninstallKeyPath);
        key.SetValue("DisplayName", "Swivurl");
        key.SetValue("DisplayVersion", version);
        key.SetValue("Publisher", "Swivurl");
        key.SetValue("DisplayIcon", $"{AppPath},0");
        key.SetValue("InstallLocation", installDir);
        key.SetValue("UninstallString", $"\"{LauncherPath}\" --uninstall");
        key.SetValue("QuietUninstallString", $"\"{LauncherPath}\" --uninstall --quiet");
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        key.SetValue("EstimatedSize", (int)(DirectorySize(installDir) / 1024), RegistryValueKind.DWord);
        key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
    }

    /// <summary>Removes the shortcut and the uninstall entry. Program files are removed by <see cref="ScheduleFolderRemoval"/>.</summary>
    public void RemoveEntries()
    {
        try { if (File.Exists(ShortcutPath)) File.Delete(ShortcutPath); }
        catch (IOException ex) { Log.Warn($"Could not remove the shortcut: {ex.Message}"); }
        registryRoot.DeleteSubKeyTree(UninstallKeyPath, throwOnMissingSubKey: false);
    }

    /// <summary>
    /// The uninstaller runs from inside the folder it removes, so a hidden cmd waits for it to exit
    /// and then deletes the folder.
    /// </summary>
    public void ScheduleFolderRemoval()
    {
        if (!Directory.Exists(installDir))
            return;
        var psi = new ProcessStartInfo("cmd.exe", $"/d /c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"{installDir}\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            WorkingDirectory = Path.GetTempPath(),
        };
        Process.Start(psi)?.Dispose();
    }

    /// <summary>Stops running copies from the install folder (they lock their files).</summary>
    public void StopRunningCopies(TimeSpan wait)
    {
        // Ask politely first: the app saves nothing on exit, but this removes its tray icon cleanly.
        // Not in the sandbox: the pipe is shared, so it would close a real copy running elsewhere.
        if (!Storage.AppPaths.IsRedirected)
            Ipc.PipeChannel.TrySend(new Ipc.LaunchRequest { Command = Ipc.LaunchRequest.ExitCommand });

        foreach (var name in new[] { Path.GetFileNameWithoutExtension(AppExe) })
        {
            foreach (var process in Process.GetProcessesByName(name))
            {
                using (process)
                {
                    try
                    {
                        string? path = process.MainModule?.FileName;
                        if (path is null || !path.StartsWith(installDir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
                            continue;
                        if (!process.WaitForExit(wait))
                            process.Kill();
                        process.WaitForExit(wait);
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
                    {
                        Log.Warn($"Could not stop a running copy: {ex.Message}");
                    }
                }
            }
        }
    }

    private static void DeleteWithRetry(string dir)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Delete(dir, recursive: true);
                return;
            }
            catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && attempt < 10)
            {
                Thread.Sleep(300); // a process that was just stopped may still hold a file for a moment
            }
        }
    }

    private static long DirectorySize(string dir) =>
        Directory.Exists(dir) ? new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) : 0;
}
