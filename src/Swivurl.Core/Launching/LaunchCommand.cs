using Swivurl.Core.Models;

namespace Swivurl.Core.Launching;

public sealed record LaunchCommand(string FileName, string Arguments, bool UseShellExecute = false);

public static class LaunchCommandBuilder
{
    /// <summary>
    /// Only real web links reach a browser's command line. A value starting with "-" would otherwise be
    /// read as a browser switch, a known way to abuse URL handlers.
    /// </summary>
    public static LaunchCommand ForBrowser(BrowserEntry browser, string url, bool openPrivate)
    {
        if (!Routing.RoutePlanner.IsBrowsable(url))
            throw new ArgumentException("Not a web link or a local web page.", nameof(url));
        if (string.IsNullOrWhiteSpace(browser.ExecutablePath))
            throw new InvalidOperationException($"Browser \"{browser.Name}\" has no executable path.");

        var family = BrowserKind.FamilyOf(browser.ExecutablePath);
        var parts = new List<string?> { browser.ExtraArguments };

        if (!string.IsNullOrWhiteSpace(browser.Profile) && !ContainsSwitch(browser.ExtraArguments, family))
        {
            parts.Add(family switch
            {
                BrowserFamily.Firefox => "-P " + CommandLine.Quote(browser.Profile.Trim()),
                _ => "--profile-directory=" + CommandLine.Quote(browser.Profile.Trim()),
            });
        }

        if (openPrivate)
            parts.Add(string.IsNullOrWhiteSpace(browser.PrivateArgument)
                ? BrowserKind.DefaultPrivateArgument(browser.ExecutablePath)
                : browser.PrivateArgument);

        parts.Add(CommandLine.Quote(url));
        return new LaunchCommand(browser.ExecutablePath, CommandLine.Join(parts));
    }

    public static LaunchCommand ForFileRule(FileRule rule, string url)
    {
        RequireWebUrl(url);
        return new LaunchCommand(rule.AppPath, CommandLine.Join([rule.ExtraArguments, CommandLine.Quote(url)]));
    }

    /// <summary>zoommtg://, msteams:// and the like are opened by whatever app Windows has registered.</summary>
    public static LaunchCommand ForExternal(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.IsFile || uri.IsUnc)
            throw new ArgumentException("Refusing to open a non-URL or local file path.", nameof(url));
        return new LaunchCommand(url, "", UseShellExecute: true);
    }

    private static void RequireWebUrl(string url)
    {
        if (!Routing.RoutePlanner.IsWebUrl(url))
            throw new ArgumentException("Not an http(s) link.", nameof(url)); // the link itself stays out of logs
    }

    private static bool ContainsSwitch(string? args, BrowserFamily family)
    {
        if (string.IsNullOrWhiteSpace(args))
            return false;
        return family == BrowserFamily.Firefox
            ? args.Contains("-P ", StringComparison.OrdinalIgnoreCase) || args.Contains("-profile", StringComparison.OrdinalIgnoreCase)
            : args.Contains("--profile-directory", StringComparison.OrdinalIgnoreCase);
    }
}
