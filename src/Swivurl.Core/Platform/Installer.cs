using System.Diagnostics;
using System.IO.Compression;
using Microsoft.Win32;
using Swivurl.Core.Diagnostics;

namespace Swivurl.Core.Platform;

/// <summary>
/// Per-user install: no administrator rights, nothing outside the user's profile and HKCU.
///   files      %LOCALAPPDATA%\Programs\Swivurl
///   shortcut   Start menu\Programs\Swivurl.lnk (and, if chosen, Desktop\Swivurl.lnk)
///   uninstall  HKCU\...\Uninstall\Swivurl  (Settings → Apps → Installed apps)
/// Settings and history live elsewhere (%APPDATA%\Swivurl, %LOCALAPPDATA%\Swivurl) and survive
/// uninstalling and reinstalling.
/// </summary>
public sealed class Installer(string installDir, string startMenuDir, RegistryKey registryRoot, string? desktopDir = null)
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
              Registry.CurrentUser.CreateSubKey(SandboxRegistryPath),
              Path.Combine(Storage.AppPaths.LocalDir, "Desktop"))
        : new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Swivurl"),
              Environment.GetFolderPath(Environment.SpecialFolder.Programs),
              Registry.CurrentUser,
              Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));

    public string InstallDir => installDir;
    public string AppPath => Path.Combine(installDir, AppExe);
    public string LauncherPath => Path.Combine(installDir, LauncherExe);
    public string ShortcutPath => Path.Combine(startMenuDir, "Swivurl.lnk");
    public string? DesktopShortcutPath => desktopDir is null ? null : Path.Combine(desktopDir, "Swivurl.lnk");

    /// <summary>The version in the uninstall entry, or null when Swivurl is not installed.</summary>
    public string? InstalledVersion
    {
        get
        {
            using var key = registryRoot.OpenSubKey(UninstallKeyPath);
            return key?.GetValue("DisplayVersion") as string;
        }
    }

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
        string staging = NewStaging();
        ZipFile.ExtractToDirectory(payloadZip, staging);
        Commit(staging);
    }

    /// <summary>
    /// Same as <see cref="InstallFiles(Stream)"/> from an unpacked copy of the program (the setup window runs
    /// from one), reporting progress from 0 to 1 by bytes copied.
    /// </summary>
    public void InstallFiles(string sourceDir, IProgress<double>? progress = null)
    {
        string staging = NewStaging();
        var files = new DirectoryInfo(sourceDir).GetFiles("*", SearchOption.AllDirectories);
        long total = Math.Max(1, files.Sum(f => f.Length)), done = 0;
        foreach (var file in files)
        {
            string target = Path.Combine(staging, Path.GetRelativePath(sourceDir, file.FullName));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            file.CopyTo(target);
            done += file.Length;
            progress?.Report((double)done / total);
        }
        Commit(staging);
    }

    private string NewStaging()
    {
        string staging = installDir.TrimEnd('\\') + ".new";
        if (Directory.Exists(staging))
            Directory.Delete(staging, recursive: true);
        Directory.CreateDirectory(staging);
        return staging;
    }

    private void Commit(string staging)
    {
        if (!File.Exists(Path.Combine(staging, AppExe)) || !File.Exists(Path.Combine(staging, LauncherExe)))
        {
            Directory.Delete(staging, recursive: true);
            throw new InvalidDataException("The installer is damaged: the program files are missing from it.");
        }

        // Move the old copy aside rather than deleting it in place: Windows refuses to rename a folder while a
        // program in it runs, so a copy that could not be stopped fails the install before anything changes.
        // Deleting in place would remove the files that are not locked and leave a broken install.
        string old = installDir.TrimEnd('\\') + ".old";
        if (Directory.Exists(old))
        {
            try { DeleteWithRetry(old); }
            catch
            {
                // A copy left from an earlier update is still in use: the install stops here, and the
                // unpacked files must not stay behind (tens of MB) until the next attempt.
                Directory.Delete(staging, recursive: true);
                throw;
            }
        }
        bool hadOld = Directory.Exists(installDir);
        if (hadOld)
        {
            try { MoveWithRetry(installDir, old); }
            catch
            {
                Directory.Delete(staging, recursive: true);
                throw;
            }
        }
        Directory.CreateDirectory(Path.GetDirectoryName(installDir)!);
        try
        {
            MoveWithRetry(staging, installDir);
        }
        catch
        {
            // Put the previous copy back, so a failed update never leaves the user without Swivurl.
            if (hadOld && !Directory.Exists(installDir))
            {
                try { MoveWithRetry(old, installDir); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Error("Could not restore the previous copy", ex); }
            }
            try { Directory.Delete(staging, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Warn($"Could not remove {staging}: {ex.Message}"); }
            throw;
        }
        if (hadOld)
        {
            try { DeleteWithRetry(old); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Warn($"Could not remove the previous copy: {ex.Message}"); }
        }
    }

    private static void MoveWithRetry(string from, string to)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Move(from, to);
                return;
            }
            catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && attempt < 10)
            {
                Thread.Sleep(300); // a process that was just stopped may still hold a file for a moment
            }
        }
    }

    public void CreateShortcut() =>
        ShellLink.Create(ShortcutPath, AppPath, description: "Choose which browser opens each link");

    public void CreateDesktopShortcut()
    {
        if (DesktopShortcutPath is { } path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            ShellLink.Create(path, AppPath, description: "Choose which browser opens each link");
        }
    }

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

    /// <summary>Removes the shortcut, the uninstall entry and the name and logo for notifications. Program files are removed by <see cref="ScheduleFolderRemoval"/>.</summary>
    public void RemoveEntries()
    {
        foreach (var shortcut in new[] { ShortcutPath, DesktopShortcutPath })
        {
            try { if (shortcut is not null && File.Exists(shortcut)) File.Delete(shortcut); }
            catch (IOException ex) { Log.Warn($"Could not remove the shortcut {shortcut}: {ex.Message}"); }
        }
        registryRoot.DeleteSubKeyTree(UninstallKeyPath, throwOnMissingSubKey: false);
        NotificationIdentity.Unregister(registryRoot);
    }

    /// <summary>
    /// The uninstaller runs from inside the folder it removes, so a hidden cmd deletes the folder once it
    /// has exited: it tries every second for half a minute (an antivirus scan can hold a file for a while).
    /// The path goes through an environment variable, so a folder name with &amp;, ^ or % is never parsed
    /// as part of the command.
    /// </summary>
    public void ScheduleFolderRemoval()
    {
        if (!Directory.Exists(installDir))
            return;
        var psi = new ProcessStartInfo("cmd.exe",
            "/d /c for /l %i in (1,1,30) do @(ping -n 2 127.0.0.1 >nul & rmdir /s /q \"%SWIVURL_REMOVE%\" 2>nul & if not exist \"%SWIVURL_REMOVE%\" exit /b 0)")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            WorkingDirectory = Path.GetTempPath(),
        };
        psi.Environment["SWIVURL_REMOVE"] = installDir.TrimEnd('\\');
        Process.Start(psi)?.Dispose();
    }

    /// <summary>Stops running copies from the install folder (they lock their files).</summary>
    public void StopRunningCopies(TimeSpan wait)
    {
        // Ask politely first: the app finishes writing settings and removes its tray icon. A sandbox has its
        // own pipe, so this never reaches a real copy running elsewhere.
        Ipc.PipeChannel.TrySend(new Ipc.LaunchRequest { Command = Ipc.LaunchRequest.ExitCommand });

        // The launcher too: one may still be expanding a short link or waiting for the app, holding its file.
        // It finishes within seconds; only one that does not is stopped.
        foreach (var name in new[] { Path.GetFileNameWithoutExtension(AppExe), Path.GetFileNameWithoutExtension(LauncherExe) })
        {
            foreach (var process in Process.GetProcessesByName(name))
            {
                using (process)
                {
                    if (process.Id == Environment.ProcessId)
                        continue; // uninstalling runs from the launcher itself
                    try
                    {
                        string? path = process.MainModule?.FileName;
                        if (path is null || !Path.GetFullPath(path).StartsWith(Path.GetFullPath(installDir).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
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
