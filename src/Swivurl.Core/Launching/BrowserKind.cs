namespace Swivurl.Core.Launching;

public enum BrowserFamily { Unknown, Chromium, Firefox }

public static class BrowserKind
{
    // Exact executable names. The old code used Contains("arc"), which also matched e.g. "search.exe".
    private static readonly Dictionary<string, (BrowserFamily Family, string PrivateArg)> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["chrome"] = (BrowserFamily.Chromium, "--incognito"),
        ["chromium"] = (BrowserFamily.Chromium, "--incognito"),
        ["msedge"] = (BrowserFamily.Chromium, "--inprivate"),
        ["brave"] = (BrowserFamily.Chromium, "--incognito"),
        ["vivaldi"] = (BrowserFamily.Chromium, "--incognito"),
        ["opera"] = (BrowserFamily.Chromium, "--private"),

        ["arc"] = (BrowserFamily.Chromium, "--incognito"),
        ["thorium"] = (BrowserFamily.Chromium, "--incognito"),
        ["yandex"] = (BrowserFamily.Chromium, "--incognito"),
        ["firefox"] = (BrowserFamily.Firefox, "-private-window"),
        ["librewolf"] = (BrowserFamily.Firefox, "-private-window"),
        ["waterfox"] = (BrowserFamily.Firefox, "-private-window"),
        ["floorp"] = (BrowserFamily.Firefox, "-private-window"),
        ["zen"] = (BrowserFamily.Firefox, "-private-window"),
        ["mullvadbrowser"] = (BrowserFamily.Firefox, "-private-window"),
    };

    /// <summary>A process or file name (without ".exe") of a browser Swivurl knows.</summary>
    public static bool IsKnownName(string name) => Known.ContainsKey(name);

    public static BrowserFamily FamilyOf(string executablePath) =>
        Lookup(executablePath) is { } k ? k.Family : BrowserFamily.Unknown;

    /// <summary>
    /// The private-window switch of a known browser; null for one Swivurl does not know. Guessing the
    /// Chromium switch for those could make an unrelated program misread it (or open a normal window
    /// while the user believes it is private), so the user sets it in the browser's settings instead.
    /// </summary>
    public static string? DefaultPrivateArgument(string executablePath) =>
        Lookup(executablePath)?.PrivateArg;

    /// <summary>
    /// Generic file names are recognized by their folder only: Opera starts from "launcher.exe" and Yandex
    /// from "browser.exe", names plenty of other programs use too.
    /// </summary>
    private static (BrowserFamily Family, string PrivateArg)? Lookup(string executablePath)
    {
        string name = Path.GetFileNameWithoutExtension(executablePath);
        if (Known.TryGetValue(name, out var k))
            return k;
        if (name.Equals("launcher", StringComparison.OrdinalIgnoreCase) && executablePath.Contains("Opera", StringComparison.OrdinalIgnoreCase))
            return (BrowserFamily.Chromium, "--private");
        if (name.Equals("browser", StringComparison.OrdinalIgnoreCase) && executablePath.Contains("Yandex", StringComparison.OrdinalIgnoreCase))
            return (BrowserFamily.Chromium, "--incognito");
        return null;
    }
}
