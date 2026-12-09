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
    IReadOnlyList<string>? Trace = null)
{
    public bool IsWebUrl => RoutePlanner.IsWebUrl(Url);
}

/// <summary>
/// Pure decision logic shared by the launcher, the picker and the rule tester. It never starts a
/// process or touches the disk, which is what makes it testable.
/// Order: rewrite → clean → file rules → routing rules → picker.
/// </summary>
public static class RoutePlanner
{
    public static RoutePlan Plan(string? input, RouteContext context, Settings settings)
    {
        var trace = new List<string>();
        string original = input?.Trim() ?? "";
        string url = original;

        if (url.Length == 0)
        {
            trace.Add("No link given.");
            return new RoutePlan(original, url, RouteAction.ShowPicker, Trace: trace);
        }

        var rewrite = UrlRewriter.Rewrite(url, settings.RewriteRules);
        if (rewrite.IsRewritten)
        {
            trace.Add($"Rewritten by \"{rewrite.Rule!.Name}\": {rewrite.Url}");
            url = rewrite.Url;
            if (!IsWebUrl(url))
                return new RoutePlan(original, url, RouteAction.OpenExternal, Rewrite: rewrite.Rule, Trace: trace);
        }

        if (!IsWebUrl(url))
        {
            trace.Add("Not a web link; asking the user.");
            return new RoutePlan(original, url, RouteAction.ShowPicker, Rewrite: rewrite.Rule, Trace: trace);
        }

        string cleaned = UrlCleaner.Clean(url, settings.Cleaner);
        if (!ReferenceEquals(cleaned, url) && cleaned != url)
        {
            trace.Add($"Tracking removed: {cleaned}");
            url = cleaned;
        }

        if (FileRuleMatcher.Find(url, settings.FileRules) is { } fileRule)
        {
            trace.Add($"File rule \"{fileRule.Name}\" → {fileRule.AppPath}");
            return new RoutePlan(original, url, RouteAction.OpenWithApp, FileRule: fileRule, Rewrite: rewrite.Rule, Trace: trace);
        }

        foreach (var rule in settings.Rules)
        {
            if (!RuleConditions.Matches(rule, url, context))
                continue;

            var browser = settings.Browsers.FirstOrDefault(b => b.Id == rule.TargetBrowserId);
            if (browser is null || !browser.IsInstalled)
            {
                trace.Add($"Rule \"{rule.Name}\" matched but its browser is missing; checking the next rule.");
                continue;
            }

            if (settings.General.OpenDirectlyOnRuleMatch)
            {
                trace.Add($"Rule \"{rule.Name}\" → {browser.Name}{(rule.OpenPrivate ? " (private)" : "")}");
                return new RoutePlan(original, url, RouteAction.OpenInBrowser, browser, rule.OpenPrivate, Rule: rule, Rewrite: rewrite.Rule, Trace: trace);
            }

            trace.Add($"Rule \"{rule.Name}\" suggests {browser.Name}; asking the user.");
            return new RoutePlan(original, url, RouteAction.ShowPicker, browser, rule.OpenPrivate, Rule: rule, Rewrite: rewrite.Rule, Trace: trace);
        }

        trace.Add("No rule matched; asking the user.");
        return new RoutePlan(original, url, RouteAction.ShowPicker, Rewrite: rewrite.Rule, Trace: trace);
    }

    public static bool IsWebUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}
