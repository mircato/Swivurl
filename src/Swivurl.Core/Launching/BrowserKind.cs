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
        ["launcher"] = (BrowserFamily.Chromium, "--private"), // Opera's stub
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

    public static BrowserFamily FamilyOf(string executablePath) =>
        Known.TryGetValue(Path.GetFileNameWithoutExtension(executablePath), out var k) ? k.Family : BrowserFamily.Unknown;

    /// <summary>Unknown browsers get the Chromium switch, the most common engine.</summary>
    public static string DefaultPrivateArgument(string executablePath) =>
        Known.TryGetValue(Path.GetFileNameWithoutExtension(executablePath), out var k) ? k.PrivateArg : "--incognito";
}
