using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Swivurl.Core.Platform;

/// <summary>
/// Makes Swivurl appear in Settings › Default apps, entirely under HKEY_CURRENT_USER (no admin).
/// Windows protects the actual default choice, so the user still selects Swivurl once in Settings.
/// </summary>
public static class BrowserRegistration
{
    public const string ClientKeyName = "Swivurl";
    private const string DisplayName = "Swivurl";
    private const string ProgId = "SwivurlURL";
    private const string HtmlProgId = "SwivurlHTML";
    private static string ClientKey => $@"SOFTWARE\Clients\StartMenuInternet\{ClientKeyName}";

    public static bool IsRegistered(string launcherPath)
    {
        using var key = Registry.CurrentUser.OpenSubKey($@"{ClientKey}\shell\open\command");
        return key?.GetValue(null) is string cmd && cmd.Contains(launcherPath, StringComparison.OrdinalIgnoreCase);
    }

    public static void Register(string launcherPath)
    {
        string command = $"\"{launcherPath}\" \"%1\"";
        string icon = $"\"{launcherPath}\",0";

        using (var client = Registry.CurrentUser.CreateSubKey(ClientKey))
        {
            client.SetValue(null, DisplayName);
            using (var defaultIcon = client.CreateSubKey("DefaultIcon")) defaultIcon.SetValue(null, icon);
            using (var open = client.CreateSubKey(@"shell\open\command")) open.SetValue(null, $"\"{launcherPath}\"");

            using var caps = client.CreateSubKey("Capabilities");
            caps.SetValue("ApplicationName", DisplayName);
            caps.SetValue("ApplicationDescription", "Opens every link in the right browser.");
            caps.SetValue("ApplicationIcon", icon);
            using (var urls = caps.CreateSubKey("URLAssociations"))
            {
                urls.SetValue("http", ProgId);
                urls.SetValue("https", ProgId);
            }
            using (var files = caps.CreateSubKey("FileAssociations"))
            {
                files.SetValue(".htm", HtmlProgId);
                files.SetValue(".html", HtmlProgId);
            }
            using (var startMenu = caps.CreateSubKey("StartMenu")) startMenu.SetValue("StartMenuInternet", ClientKeyName);
        }

        foreach (var (progId, friendly, isUrl) in new[] { (ProgId, "Swivurl link", true), (HtmlProgId, "Swivurl HTML document", false) })
        {
            using var prog = Registry.CurrentUser.CreateSubKey($@"SOFTWARE\Classes\{progId}");
            prog.SetValue(null, friendly);
            if (isUrl) prog.SetValue("URL Protocol", "");
            using (var di = prog.CreateSubKey("DefaultIcon")) di.SetValue(null, icon);
            using (var cmd = prog.CreateSubKey(@"shell\open\command")) cmd.SetValue(null, command);
        }

        using (var apps = Registry.CurrentUser.CreateSubKey(@"SOFTWARE\RegisteredApplications"))
            apps.SetValue(ClientKeyName, $@"{ClientKey}\Capabilities");

        NotifyShell();
    }

    public static void Unregister()
    {
        Registry.CurrentUser.DeleteSubKeyTree(ClientKey, throwOnMissingSubKey: false);
        Registry.CurrentUser.DeleteSubKeyTree($@"SOFTWARE\Classes\{ProgId}", throwOnMissingSubKey: false);
        Registry.CurrentUser.DeleteSubKeyTree($@"SOFTWARE\Classes\{HtmlProgId}", throwOnMissingSubKey: false);
        using (var apps = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\RegisteredApplications", writable: true))
            apps?.DeleteValue(ClientKeyName, throwOnMissingValue: false);
        NotifyShell();
    }

    /// <summary>Opens Settings › Default apps scrolled to Swivurl.</summary>
    public const string DefaultAppsSettingsUri = "ms-settings:defaultapps?registeredAppUser=Swivurl";

    private static void NotifyShell() =>
        NativeMethods.SHChangeNotify(NativeMethods.SHCNE_ASSOCCHANGED, NativeMethods.SHCNF_IDLIST, 0, 0);
}

public static partial class DefaultBrowserCheck
{
    /// <summary>True when the user picked Swivurl for https links in Settings › Default apps.</summary>
    /// <summary>
    /// Both web schemes: with only https set, plain http links (still common in old mail and documents)
    /// would go past Swivurl while it reported itself as the default.
    /// </summary>
    public static bool IsSwivurlDefault() =>
        string.Equals(CurrentProgId("https"), "SwivurlURL", StringComparison.OrdinalIgnoreCase) &&
        string.Equals(CurrentProgId("http"), "SwivurlURL", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Asks the shell which handler a web scheme uses now. Windows has moved where it stores this
    /// (UserChoice, then UserChoiceLatest with a ProgId subkey on newer builds), so the registry is
    /// only read when the shell call fails.
    /// </summary>
    public static string? CurrentProgId(string scheme)
    {
        const uint ASSOCF_IS_PROTOCOL = 0x1000, ASSOCSTR_PROGID = 20;
        var buffer = new char[256];
        uint length = (uint)buffer.Length;
        if (AssocQueryStringW(ASSOCF_IS_PROTOCOL, ASSOCSTR_PROGID, scheme, null, buffer, ref length) == 0 && length > 1)
            return new string(buffer, 0, (int)length - 1);

        string root = $@"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\{scheme}\";
        foreach (var path in new[] { root + @"UserChoiceLatest\ProgId", root + "UserChoiceLatest", root + "UserChoice" })
        {
            using var key = Registry.CurrentUser.OpenSubKey(path);
            if (key?.GetValue("ProgId") is string progId && progId.Length > 0)
                return progId;
        }
        return null;
    }

    [LibraryImport("shlwapi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int AssocQueryStringW(uint flags, uint str, string assoc, string? extra, [Out] char[] output, ref uint length);
}
