using Swivurl.Core.Models;

namespace Swivurl.Core.Routing;

public enum RouteAction
{
    /// <summary>Open <see cref="RoutePlan.Browser"/> directly.</summary>
    OpenInBrowser,

    /// <summary>Open with <see cref="RoutePlan.FileRule"/>'s app (e.g. a PDF reader).</summary>
    OpenWithApp,

    /// <summary>A rewrite produced a non-web link (zoommtg://, msteams://); hand it to Windows.</summary>
    OpenExternal,

    /// <summary>Ask the user. <see cref="RoutePlan.Browser"/> may hold a suggested choice.</summary>
    ShowPicker,
}

public sealed record RoutePlan(
    string OriginalUrl,
    string Url,
    RouteAction Action,
    BrowserEntry? Browser = null,
    bool OpenPrivate = false,
    FileRule? FileRule = null,
    Rule? Rule = null,
    RewriteRule? Rewrite = null,
    IReadOnlyList<RouteStep>? Trace = null)
{
    public bool IsWebUrl => RoutePlanner.IsWebUrl(Url);

    /// <summary>What Swivurl did to the link on the way, for the picker to say.</summary>
    public LinkChanges Changes => Trace is null ? LinkChanges.None : Trace.Aggregate(LinkChanges.None, (all, step) => all | step.Kind switch
    {
        RouteStepKind.Unwrapped => LinkChanges.Unwrapped,
        RouteStepKind.ScannerKept => LinkChanges.Scanned,
        RouteStepKind.TrackingRemoved => LinkChanges.TrackingRemoved,
        RouteStepKind.Rewritten => LinkChanges.Rewritten,
        _ => LinkChanges.None,
    });

    /// <summary>Something a browser can show: a web link, or a local .html file opened from Explorer.</summary>
    public bool IsBrowsable => RoutePlanner.IsBrowsable(Url);
}

/// <summary>What happened to a link before it opened. Flags: several can apply to one link.</summary>
[Flags]
public enum LinkChanges
{
    None = 0,
    /// <summary>A short link (bit.ly) was looked up.</summary>
    Expanded = 1,
    /// <summary>A redirect (Google, Facebook) was skipped: the real link opens directly.</summary>
    Unwrapped = 2,
    /// <summary>Rules looked at the real link inside Safe Links; it still opens through the check.</summary>
    Scanned = 4,
    TrackingRemoved = 8,
    Rewritten = 16,
}

/// <summary>
/// Pure decision logic shared by the launcher, the picker and the rule tester. It never starts a
/// process or touches the disk, which is what makes it testable.
/// Order: unwrap redirects → rewrite → clean → file rules → routing rules → picker.
/// </summary>
public enum RouteStepKind
{
    NoLink, LocalPage, Rewritten, NotWeb, TrackingRemoved, FileRule, RuleBrowserMissing, RuleOpens, RuleSuggests, NoRule,
    Unwrapped, ScannerKept,
}

/// <summary>
/// One step of how a link was decided, for the link tester. Data rather than a sentence, so the app
/// can say it in the user's language; <see cref="ToString"/> is the English one for logs and tests.
/// </summary>
public sealed record RouteStep(RouteStepKind Kind, string? Name = null, string? Detail = null, bool Private = false)
{
    public override string ToString() => Kind switch
    {
        RouteStepKind.NoLink => "No link given.",
        RouteStepKind.LocalPage => "Local page; asking the user.",
        RouteStepKind.Rewritten => $"Rewritten by \"{Name}\": {Detail}",
        RouteStepKind.Unwrapped => $"Redirect by {Name} skipped: {Detail}",
        RouteStepKind.ScannerKept => $"Checked by {Name}; rules see {Detail}",
        RouteStepKind.NotWeb => "Not a web link; asking the user.",
        RouteStepKind.TrackingRemoved => $"Tracking removed: {Detail}",
        RouteStepKind.FileRule => $"File rule \"{Name}\" → {Detail}",
        RouteStepKind.RuleBrowserMissing => $"Rule \"{Name}\" matched but its browser is missing; checking the next rule.",
        RouteStepKind.RuleOpens => $"Rule \"{Name}\" → {Detail}{(Private ? " (private)" : "")}",
        RouteStepKind.RuleSuggests => $"Rule \"{Name}\" suggests {Detail}; asking the user.",
        _ => "No rule matched; asking the user.",
    };
}

public static class RoutePlanner
{
    /// <param name="applyRewrites">
    /// False to plan the link as it came, as when the app a rewrite pointed to (Zoom, Teams) is not installed.
    /// </param>
    public static RoutePlan Plan(string? input, RouteContext context, Settings settings, bool applyRewrites = true)
    {
        var trace = new List<RouteStep>();
        string original = input?.Trim() ?? "";
        string url = original;

        if (url.Length == 0)
        {
            trace.Add(new(RouteStepKind.NoLink));
            return new RoutePlan(original, url, RouteAction.ShowPicker, Trace: trace);
        }

        // Windows hands over a path when Swivurl opens .html files: a browser shows it, no rule applies.
        if (LocalPage(url) is { } page)
        {
            trace.Add(new(RouteStepKind.LocalPage));
            return new RoutePlan(original, page, RouteAction.ShowPicker, Trace: trace);
        }

        // Rules look at the real link inside a redirect. A security scanner's link is kept for opening,
        // so the organization's check still runs; any other redirect is skipped.
        string? scanned = null;
        if (settings.General.UnwrapRedirects && RedirectUnwrapper.Unwrap(url) is { } inner)
        {
            trace.Add(new(inner.KeepWrapper ? RouteStepKind.ScannerKept : RouteStepKind.Unwrapped, inner.Service, inner.Url));
            if (inner.KeepWrapper)
                scanned = url;
            url = inner.Url;
        }

        var rewrite = applyRewrites ? UrlRewriter.Rewrite(url, settings.RewriteRules) : new RewriteResult(url, null);
        if (rewrite.IsRewritten)
        {
            trace.Add(new(RouteStepKind.Rewritten, rewrite.Rule!.Name, rewrite.Url));
            url = rewrite.Url;
            scanned = null; // the user's own rule turned it into another link (a meeting app): that one opens
            if (!IsWebUrl(url))
                return new RoutePlan(original, url, RouteAction.OpenExternal, Rewrite: rewrite.Rule, Trace: trace);
        }

        if (!IsWebUrl(url))
        {
            trace.Add(new(RouteStepKind.NotWeb));
            return new RoutePlan(original, url, RouteAction.ShowPicker, Rewrite: rewrite.Rule, Trace: trace);
        }

        // Through a scanner the link opens as it came, so cleaning the inner one would change nothing.
        string cleaned = scanned is null ? UrlCleaner.Clean(url, settings.Cleaner) : url;
        if (!ReferenceEquals(cleaned, url) && cleaned != url)
        {
            trace.Add(new(RouteStepKind.TrackingRemoved, Detail: cleaned));
            url = cleaned;
        }

        // Rules decide on the real link; what opens is the scanner's link when there is one.
        string open = scanned ?? url;

        if (FileRuleMatcher.Find(url, settings.FileRules) is { } fileRule)
        {
            trace.Add(new(RouteStepKind.FileRule, fileRule.Name, fileRule.AppPath));
            return new RoutePlan(original, open, RouteAction.OpenWithApp, FileRule: fileRule, Rewrite: rewrite.Rule, Trace: trace);
        }

        foreach (var rule in settings.Rules)
        {
            if (!RuleConditions.Matches(rule, url, context))
                continue;

            var browser = settings.Browsers.FirstOrDefault(b => b.Id == rule.TargetBrowserId);
            if (browser is null || !browser.IsInstalled)
            {
                trace.Add(new(RouteStepKind.RuleBrowserMissing, rule.Name));
                continue;
            }

            if (settings.General.OpenDirectlyOnRuleMatch)
            {
                trace.Add(new(RouteStepKind.RuleOpens, rule.Name, browser.Name, rule.OpenPrivate));
                return new RoutePlan(original, open, RouteAction.OpenInBrowser, browser, rule.OpenPrivate, Rule: rule, Rewrite: rewrite.Rule, Trace: trace);
            }

            trace.Add(new(RouteStepKind.RuleSuggests, rule.Name, browser.Name));
            return new RoutePlan(original, open, RouteAction.ShowPicker, browser, rule.OpenPrivate, Rule: rule, Rewrite: rewrite.Rule, Trace: trace);
        }

        trace.Add(new(RouteStepKind.NoRule));
        return new RoutePlan(original, open, RouteAction.ShowPicker, Rewrite: rewrite.Rule, Trace: trace);
    }

    public static bool IsWebUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    public static bool IsBrowsable(string url) => IsWebUrl(url) || LocalPage(url) == url;

    private static readonly string[] PageExtensions = [".htm", ".html", ".xhtml", ".mht", ".mhtml"];

    /// <summary>
    /// A path or file: URL of a local web page, as a file:/// URL, or null. Only page extensions are accepted,
    /// so a link can never make a browser open an arbitrary file. Pages on a network share
    /// (\\server\share, file://server/...) are refused: opening one makes Windows sign in to that server,
    /// which hands it the user's NTLM hash.
    /// </summary>
    public static string? LocalPage(string url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri) || !uri.IsFile || uri.IsUnc)
            return null;
        string ext = Path.GetExtension(uri.LocalPath);
        return PageExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase) ? uri.AbsoluteUri : null;
    }
}
