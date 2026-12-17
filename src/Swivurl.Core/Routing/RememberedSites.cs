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

        // Replace an earlier "remember" for the same site instead of stacking duplicates, in its place.
        // Rules written by hand are never removed, even when they look the same.
        int index = settings.Rules.FindIndex(r => IsRememberedFor(r, host));
        settings.Rules.RemoveAll(r => IsRememberedFor(r, host));

        // A new one goes first, so it wins over broader rules (it is the user's most recent choice), but
        // after any narrower rule for this site: "from Slack", "on weekdays", a path, a subdomain.
        if (index < 0)
            index = settings.Rules.FindLastIndex(r => IsNarrowerFor(r, host)) + 1;

        var rule = new Rule { Name = host, UrlPattern = host, TargetBrowserId = browser.Id, OpenPrivate = openPrivate, Remembered = true };
        settings.Rules.Insert(index, rule);
        return rule;
    }

    private static bool IsRememberedFor(Rule r, string host) =>
        r.PatternKind == PatternKind.Auto && HasNoConditions(r) &&
        string.Equals(r.UrlPattern, host, StringComparison.OrdinalIgnoreCase) &&
        // Before 2.0.2 the flag did not exist; those rules are recognized by the name the picker gave them.
        (r.Remembered || string.Equals(r.Name, host, StringComparison.OrdinalIgnoreCase));

    private static bool HasNoConditions(Rule r) =>
        r.SourceApps.Count == 0 && r.Days == DayFilter.Any && r.StartTime is null && r.EndTime is null;

    /// <summary>An enabled plain-domain rule that covers only part of what a rule for <paramref name="host"/> covers.</summary>
    private static bool IsNarrowerFor(Rule r, string host)
    {
        if (!r.Enabled || r.PatternKind != PatternKind.Auto || string.IsNullOrWhiteSpace(r.UrlPattern) ||
            r.UrlPattern.Contains('*') || r.UrlPattern.Contains('?'))
            return false;

        string p = r.UrlPattern.Trim();
        int scheme = p.IndexOf("://", StringComparison.Ordinal);
        if (scheme >= 0) p = p[(scheme + 3)..];
        int slash = p.IndexOf('/');
        string ruleHost = slash < 0 ? p : p[..slash];
        bool hasPath = slash >= 0 && p.Length > slash + 1;
        if (ruleHost.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
            ruleHost = ruleHost[4..];

        bool same = ruleHost.Equals(host, StringComparison.OrdinalIgnoreCase);
        bool sub = ruleHost.EndsWith("." + host, StringComparison.OrdinalIgnoreCase);
        bool parent = host.EndsWith("." + ruleHost, StringComparison.OrdinalIgnoreCase);

        if (sub)
            return true;                                   // mail.google.com when remembering google.com
        if (same)
            return hasPath || !HasNoConditions(r);         // google.com/work, or google.com from Slack
        return parent && !HasNoConditions(r);              // google.com from Slack, remembering mail.google.com
    }
}
