using Swivurl.Core.Models;

namespace Swivurl.Core.Routing;

/// <summary>"Always open example.com here" from the picker. The result is an ordinary rule the user can edit.</summary>
public static class RememberedSites
{
    /// <summary>The host as shown and remembered: "www." is dropped, so the rule also covers the bare domain.</summary>
    public static string HostOf(Uri uri) =>
        uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host[4..] : uri.Host;

    /// <summary>Returns the rule that was added, or null for anything but an http(s) link.</summary>
    public static Rule? Remember(Settings settings, string url, BrowserEntry browser, bool openPrivate)
    {
        // Not just "has a host": .NET gives mailto:x@y.com the host y.com.
        if (!RoutePlanner.IsWebUrl(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host))
            return null;
        string host = HostOf(uri);

        // Replace an earlier "remember" for the same site instead of stacking duplicates. Rules with
        // extra conditions (source app, days, hours) were written by hand and are left alone.
        settings.Rules.RemoveAll(r =>
            r.PatternKind == PatternKind.Auto &&
            string.Equals(r.UrlPattern, host, StringComparison.OrdinalIgnoreCase) &&
            r.SourceApps.Count == 0 && r.Days == DayFilter.Any && r.StartTime is null && r.EndTime is null);

        // First, so it wins over broader rules: it is the user's most specific, most recent choice.
        var rule = new Rule { Name = host, UrlPattern = host, TargetBrowserId = browser.Id, OpenPrivate = openPrivate };
        settings.Rules.Insert(0, rule);
        return rule;
    }
}
