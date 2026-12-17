using Swivurl.Core.Models;

namespace Swivurl.Core.Launching;

/// <summary>A private window was asked for, but the browser's private-window switch is not known.</summary>
public sealed class PrivateWindowUnknownException(string browserName)
    : InvalidOperationException($"Swivurl does not know how {browserName} opens a private window. Set it in Settings → Browsers.")
{
    public string BrowserName { get; } = browserName;
}

public sealed record LaunchCommand(string FileName, string Arguments, bool UseShellExecute = false);

/// <summary>Why a program cannot be used to open links.</summary>
public enum ProgramProblem { None, Swivurl, Script }

public static class LaunchCommandBuilder
{
    /// <summary>
    /// Swivurl itself would receive the link again and start itself in a loop. A batch file runs through
    /// cmd.exe, which reads &amp;, | and ^ in the link as commands.
    /// </summary>
    public static ProgramProblem ProblemWith(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return ProgramProblem.None;
        string file = Path.GetFileName(path.Trim().Trim('"'));
        if (file.Equals("Swivurl.exe", StringComparison.OrdinalIgnoreCase) ||
            file.Equals("Swivurl.App.exe", StringComparison.OrdinalIgnoreCase) ||
            file.StartsWith("SwivurlSetup", StringComparison.OrdinalIgnoreCase))
            return ProgramProblem.Swivurl;
        string ext = Path.GetExtension(file);
        if (ext.Equals(".bat", StringComparison.OrdinalIgnoreCase) || ext.Equals(".cmd", StringComparison.OrdinalIgnoreCase))
            return ProgramProblem.Script;
        return ProgramProblem.None;
    }

    private static void RequireUsableProgram(string? path)
    {
        if (ProblemWith(path) is not ProgramProblem.None and var problem)
            throw new InvalidOperationException(problem == ProgramProblem.Swivurl
                ? "The program is Swivurl itself, which would start itself again."
                : "Batch files cannot open links safely.");
    }

    /// <summary>
    /// Schemes Windows hands to the shell itself, used in attacks: browsing folders and searches, running
    /// diagnostics, or code. A rewrite rule may point at an app's own scheme, never at these.
    /// </summary>
    public static bool IsBlockedScheme(string scheme) => BlockedSchemes.Contains(scheme);

    private static readonly HashSet<string> BlockedSchemes = new(StringComparer.OrdinalIgnoreCase)
    {
        "file", "shell", "search", "search-ms", "ms-msdt", "ms-search", "javascript", "vbscript", "data",
        "ms-officecmd", "ms-cxh", "ms-cxh-full", "ms-appinstaller", "res", "its", "ms-its", "mk", "hcp",
        "mhtml", "ms-help", "jscript",
    };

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
        RequireUsableProgram(browser.ExecutablePath);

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
        {
            string? privateArg = string.IsNullOrWhiteSpace(browser.PrivateArgument)
                ? BrowserKind.DefaultPrivateArgument(browser.ExecutablePath)
                : browser.PrivateArgument;
            // Never open a normal window when a private one was asked for.
            parts.Add(privateArg ?? throw new PrivateWindowUnknownException(browser.Name));
        }

        parts.Add(CommandLine.Quote(url));
        return new LaunchCommand(browser.ExecutablePath, CommandLine.Join(parts));
    }

    public static LaunchCommand ForFileRule(FileRule rule, string url)
    {
        RequireWebUrl(url);
        RequireUsableProgram(rule.AppPath);
        return new LaunchCommand(rule.AppPath, CommandLine.Join([rule.ExtraArguments, CommandLine.Quote(url)]));
    }

    /// <summary>
    /// zoommtg://, msteams:// and the like are opened by whatever app Windows has registered. Never a web
    /// link: Windows would hand it to the default browser, which is Swivurl itself, and start it again.
    /// </summary>
    public static LaunchCommand ForExternal(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.IsFile || uri.IsUnc || IsBlockedScheme(uri.Scheme) ||
            uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            throw new ArgumentException("Refusing to open a web link, a non-URL, a local file path or a shell scheme.", nameof(url));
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
