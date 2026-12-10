using System.Text.Json;
using Swivurl.Core.Diagnostics;
using Swivurl.Core.Launching;
using Swivurl.Core.Models;

namespace Swivurl.Core.Platform;

public sealed record BrowserProfile(string Directory, string DisplayName, string? Account);

/// <summary>
/// Finds the profiles of an installed browser so each can be its own entry in the picker
/// ("Chrome — Work", "Chrome — Personal").
/// </summary>
public sealed class ProfileDetector(string localAppData, string roamingAppData, IReadOnlyList<string> installRoots)
{
    public static ProfileDetector ForCurrentUser() => new(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        [
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        ]);

    public List<BrowserProfile> Detect(string executablePath) => BrowserKind.FamilyOf(executablePath) switch
    {
        BrowserFamily.Chromium => ChromiumProfiles(executablePath),
        BrowserFamily.Firefox => FirefoxProfiles(executablePath),
        _ => [],
    };

    /// <summary>
    /// Chromium browsers keep profiles in %LOCALAPPDATA%\{vendor}\{product}\User Data, mirroring the
    /// install folder "...\{vendor}\{product}\Application\x.exe". Deriving it from the install path covers
    /// Chrome, Edge, Brave, Vivaldi and their Beta/Dev/Canary/Nightly channels without a hard-coded list.
    /// </summary>
    internal string? ChromiumUserDataDir(string executablePath)
    {
        string? appDir = Path.GetDirectoryName(executablePath);
        if (appDir is null || !Path.GetFileName(appDir).Equals("Application", StringComparison.OrdinalIgnoreCase))
            return null;
        string productDir = Path.GetDirectoryName(appDir)!;

        foreach (var root in installRoots.Where(r => !string.IsNullOrEmpty(r)))
        {
            string prefix = root.TrimEnd('\\') + "\\";
            if (productDir.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return Path.Combine(localAppData, productDir[prefix.Length..], "User Data");
        }
        return null;
    }

    private List<BrowserProfile> ChromiumProfiles(string executablePath)
    {
        var result = new List<BrowserProfile>();
        string? dataDir = ChromiumUserDataDir(executablePath);
        string? localState = dataDir is null ? null : Path.Combine(dataDir, "Local State");
        if (localState is null || !File.Exists(localState))
            return result;

        try
        {
            using var stream = new FileStream(localState, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var doc = JsonDocument.Parse(stream);
            if (!doc.RootElement.TryGetProperty("profile", out var profile) || !profile.TryGetProperty("info_cache", out var cache))
                return result;

            foreach (var p in cache.EnumerateObject())
            {
                string? name = Str(p.Value, "name");
                string? account = Str(p.Value, "user_name");
                string? gaia = Str(p.Value, "gaia_name");
                result.Add(new BrowserProfile(p.Name, FirstNonEmpty(name, gaia, account, p.Name)!, string.IsNullOrWhiteSpace(account) ? null : account));
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not read profiles from {localState}: {ex.Message}");
        }

        return [.. result.OrderBy(p => p.Directory == "Default" ? 0 : 1).ThenBy(p => p.Directory, StringComparer.OrdinalIgnoreCase)];
    }

    private List<BrowserProfile> FirefoxProfiles(string executablePath)
    {
        string folder = Path.GetFileNameWithoutExtension(executablePath).ToLowerInvariant() switch
        {
            "firefox" => @"Mozilla\Firefox",
            "librewolf" => "librewolf",
            "waterfox" => "Waterfox",
            "floorp" => "Floorp",
            "zen" => "zen",
            "mullvadbrowser" => @"Mullvad\MullvadBrowser",
            _ => "",
        };
        string ini = Path.Combine(roamingAppData, folder, "profiles.ini");
        if (folder.Length == 0 || !File.Exists(ini))
            return [];

        try
        {
            // profiles.ini: [Profile0] Name=default-release Path=Profiles/abc.default-release
            return [.. File.ReadAllLines(ini)
                .Where(l => l.StartsWith("Name=", StringComparison.OrdinalIgnoreCase))
                .Select(l => l[5..].Trim())
                .Where(n => n.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(n => new BrowserProfile(n, n, null))];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not read {ini}: {ex.Message}");
            return [];
        }
    }

    /// <summary>
    /// Adds one picker entry per profile for browsers that have more than one, right after the plain
    /// entry, so the user picks "Chrome — Work" directly. Returns how many entries were added.
    /// </summary>
    public int AddProfileEntries(List<BrowserEntry> browsers)
    {
        int added = 0;
        foreach (var plain in browsers.Where(b => b.Profile is null && b.IsInstalled).ToList())
        {
            var profiles = Detect(plain.ExecutablePath);
            if (profiles.Count < 2)
                continue;

            int insertAt = browsers.IndexOf(plain) + 1;
            foreach (var p in profiles)
            {
                if (browsers.Any(b => b.Profile == p.Directory && b.ExecutablePath.Equals(plain.ExecutablePath, StringComparison.OrdinalIgnoreCase)))
                    continue;
                browsers.Insert(insertAt++, new BrowserEntry
                {
                    Name = $"{plain.Name} — {p.DisplayName}",
                    ExecutablePath = plain.ExecutablePath,
                    Profile = p.Directory,
                    PrivateArgument = plain.PrivateArgument,
                });
                added++;
            }
        }
        return added;
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string? FirstNonEmpty(params string?[] values) => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
}
