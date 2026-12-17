using Swivurl.Core.Models;

namespace Swivurl.Core.Routing;

/// <summary>"Always open example.com here" from the picker. The result is an ordinary rule the user can edit.</summary>
public static class RememberedSites
{
    /// <summary>The host as shown and remembered: "www." is dropped, so the rule also covers the bare domain.</summary>
    public static string HostOf(Uri uri) => PatternMatcher.WithoutWww(uri.Host);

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

    /// <summary>
    /// An enabled Auto rule that covers only part of what a rule for <paramref name="host"/> covers: a
    /// subdomain ("mail.google.com", "*.google.com"), a path or query ("google.com/work", "google.com?hl=ar"),
    /// a port ("localhost:3000"), or conditions ("from Slack"). The remembered rule goes after these, so
    /// they keep working.
    /// </summary>
    private static bool IsNarrowerFor(Rule r, string host)
    {
        if (!r.Enabled || r.PatternKind != PatternKind.Auto || string.IsNullOrWhiteSpace(r.UrlPattern))
            return false;

        string p = r.UrlPattern.Trim();
        int scheme = p.IndexOf("://", StringComparison.Ordinal);
        if (scheme >= 0) p = p[(scheme + 3)..];
        int end = p.IndexOfAny(['/', '?', '#']);
        string authority = end < 0 ? p : p[..end];
        bool hasPath = end >= 0 && p[end..].TrimStart('/').Length > 0;
        if (p.IndexOf('*', authority.Length) >= 0)
            hasPath = true; // "github.com/org/*"

        int colon = authority.LastIndexOf(':');
        bool hasPort = colon > 0 && authority[(colon + 1)..].All(char.IsAsciiDigit) && colon < authority.Length - 1;
        if (hasPort) authority = authority[..colon];

        // "*.google.com" is every subdomain of google.com; any other "*" in the host cannot be judged here.
        bool anySubdomain = authority.StartsWith("*.", StringComparison.Ordinal);
        if (anySubdomain) authority = authority[2..];
        if (authority.Contains('*'))
            return false;
        string ruleHost = PatternMatcher.WithoutWww(authority);

        bool same = ruleHost.Equals(host, StringComparison.OrdinalIgnoreCase);
        bool sub = ruleHost.EndsWith("." + host, StringComparison.OrdinalIgnoreCase);
        bool parent = host.EndsWith("." + ruleHost, StringComparison.OrdinalIgnoreCase);

        if (sub)
            return true;                                   // mail.google.com when remembering google.com
        if (same)
            return anySubdomain || hasPath || hasPort || !HasNoConditions(r); // *.google.com, google.com/work, localhost:3000, from Slack
        return parent && !HasNoConditions(r);              // google.com from Slack, remembering mail.google.com
    }
}
