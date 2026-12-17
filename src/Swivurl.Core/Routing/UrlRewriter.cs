using System.Text.RegularExpressions;
using Swivurl.Core.Models;

namespace Swivurl.Core.Routing;

public sealed record RewriteResult(string Url, RewriteRule? Rule)
{
    public bool IsRewritten => Rule is not null;
}

public static class UrlRewriter
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(200);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Regex?> Cache = new();

    /// <summary>Parsed once per pattern for the resident app; null for an invalid pattern.</summary>
    private static Regex? Compiled(string pattern)
    {
        if (Cache.Count > 256)
            Cache.Clear();
        return Cache.GetOrAdd(pattern, static p =>
        {
            try { return new Regex(p, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Timeout); }
            catch (ArgumentException) { return null; }
        });
    }

    public static RewriteResult Rewrite(string url, IEnumerable<RewriteRule> rules)
    {
        foreach (var rule in rules)
        {
            if (!rule.Enabled || string.IsNullOrWhiteSpace(rule.Pattern) || string.IsNullOrWhiteSpace(rule.Replacement))
                continue;

            if (Compiled(rule.Pattern) is not { } regex)
                continue;

            try
            {
                // One match, reused for the replacement (IsMatch and then Replace ran the pattern twice).
                var match = regex.Match(url);
                if (!match.Success)
                    continue;

                string result = string.Concat(url.AsSpan(0, match.Index), match.Result(rule.Replacement), url.AsSpan(match.Index + match.Length));
                if (IsSafeResult(result, rule.Replacement))
                    return new RewriteResult(result, rule);
            }
            catch (RegexMatchTimeoutException)
            {
            }
        }

        return new RewriteResult(url, null);
    }

    /// <summary>
    /// The scheme of the rewritten link must be written literally in the rule ("zoommtg://...").
    /// If the replacement starts with a capture group ("$1"), the scheme would come from the incoming
    /// link instead, so only http and https are accepted. This stops a crafted link from being turned
    /// into file:, ms-settings: or similar by a loosely written rule.
    /// </summary>
    internal static bool IsSafeResult(string result, string replacement)
    {
        if (!Uri.TryCreate(result, UriKind.Absolute, out var uri))
            return false;

        int colon = replacement.IndexOf(':');
        string literalScheme = colon > 0 && !replacement[..colon].Contains('$') ? replacement[..colon] : "";

        if (literalScheme.Length > 0)
            return uri.Scheme.Equals(literalScheme, StringComparison.OrdinalIgnoreCase) && !Launching.LaunchCommandBuilder.IsBlockedScheme(uri.Scheme);

        return uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps;
    }

    internal const string OldZoomPattern = @"^https?://(?:[\w-]+\.)?zoom\.us/j/(\d+)(?:\?pwd=([\w.-]+))?.*$";

    /// <summary>The password may come anywhere in the query ("?from=slack&amp;pwd=..."), not only first.</summary>
    internal const string ZoomPattern = @"^https?://(?:[\w-]+\.)?zoom\.us/j/(\d+)(?:\?(?:[^#]*?&)?pwd=([\w.-]+))?.*$";

    public static List<RewriteRule> Templates() =>
    [
        new() { Name = "Zoom → desktop app", Enabled = false,
                Pattern = ZoomPattern,
                Replacement = "zoommtg://zoom.us/join?confno=$1&pwd=$2" },
        new() { Name = "Teams meeting → desktop app", Enabled = false,
                // Old invitations (l/meetup-join/…) and the newer short ones (meet/<id>?p=…).
                Pattern = @"^https?://teams\.microsoft\.com/((?:l/meetup-join|meet)/.*)$",
                Replacement = "msteams://teams.microsoft.com/$1" },
        new() { Name = "Reddit → old.reddit.com", Enabled = false,
                Pattern = @"^https?://(?:www\.)?reddit\.com/(.*)$",
                Replacement = "https://old.reddit.com/$1" },
    ];
}
