using System.Text;
using Swivurl.Core.Models;

namespace Swivurl.Core.Routing;

public static class UrlCleaner
{
    /// <summary>Tracking parameters removed by default. Users can disable any of them or add their own.</summary>
    public static readonly IReadOnlyList<string> DefaultParameters =
    [
        "utm_source", "utm_medium", "utm_campaign", "utm_term", "utm_content", "utm_id",
        "utm_source_platform", "utm_creative_format", "utm_marketing_tactic",
        "_ga", "_gl", "gclid", "gclsrc", "dclid", "gbraid", "wbraid",
        "fbclid", "igshid", "igsh", "msclkid", "twclid", "ttclid", "li_fat_id",
        "mc_cid", "mc_eid", "yclid", "_hsenc", "_hsmi", "mkt_tok", "oly_anon_id", "oly_enc_id",
        "si", "ref_src", "ref_url", "s_cid", "vero_id", "wickedid",
        "srsltid", "gad_source", "gad_campaignid", "mibextid", "epik", "_kx", "irclickid",
    ];

    /// <summary>
    /// Names that track on some sites but mean something else on others: removed only on these sites.
    /// "si" is YouTube's and Spotify's share id; elsewhere it may be a session or item id.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string[]> SiteOnlyParameters = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["si"] = ["youtube.com", "youtu.be", "spotify.com", "music.youtube.com"],
        ["ref_url"] = ["twitter.com", "x.com"],
    };

    /// <summary>Any utm_* parameter is tracking, not only the listed ones (utm_reader, utm_name, ...).</summary>
    private const string UtmPrefix = "utm_";

    /// <summary>The user's lists as sets, trimmed like <see cref="ActiveParameters"/> trims them.</summary>
    private sealed record Lists(string Key, HashSet<string> Active, HashSet<string> Disabled, HashSet<string> Extra);

    // A reference, so another thread reads either the old lists or the new ones, never half of each
    // (a cached tuple is a struct, which can be torn).
    private static Lists? s_lists;

    /// <summary>Built once per combination of the user's additions and removals, not for every link.</summary>
    private static Lists CachedLists(CleanerSettings settings)
    {
        string key = string.Join('\u0001', settings.ExtraParameters) + '\u0002' + string.Join('\u0001', settings.DisabledParameters);
        if (s_lists is { } cached && cached.Key == key)
            return cached;
        var lists = new Lists(key, ActiveParameters(settings), Trimmed(settings.DisabledParameters), Trimmed(settings.ExtraParameters));
        s_lists = lists;
        return lists;
    }

    private static HashSet<string> Trimmed(IEnumerable<string> names) =>
        new(names.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim()), StringComparer.OrdinalIgnoreCase);

    public static HashSet<string> ActiveParameters(CleanerSettings settings)
    {
        var set = new HashSet<string>(DefaultParameters, StringComparer.OrdinalIgnoreCase);
        foreach (var p in settings.ExtraParameters)
            if (!string.IsNullOrWhiteSpace(p)) set.Add(p.Trim());
        foreach (var p in settings.DisabledParameters)
            set.Remove(p.Trim());
        return set;
    }

    /// <summary>
    /// Removes tracking parameters while keeping everything else byte-for-byte (order, encoding, fragment).
    /// Rebuilding the query through UriBuilder can re-encode characters and break some links, so this
    /// works on the raw string instead.
    /// </summary>
    private static bool IsTracking(string key, string host, Lists lists)
    {
        bool listed = lists.Active.Contains(key) ||
            (key.StartsWith(UtmPrefix, StringComparison.OrdinalIgnoreCase) && !lists.Disabled.Contains(key));
        if (!listed)
            return false;
        // A name the user added themselves applies everywhere.
        if (SiteOnlyParameters.TryGetValue(key, out var sites) && !lists.Extra.Contains(key))
            return sites.Any(site => host.Equals(site, StringComparison.OrdinalIgnoreCase) || host.EndsWith("." + site, StringComparison.OrdinalIgnoreCase));
        return true;
    }

    private static string Unescape(string s)
    {
        try { return Uri.UnescapeDataString(s); }
        catch (UriFormatException) { return s; }
    }

    public static string Clean(string url, CleanerSettings settings)
    {
        if (!settings.Enabled || !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return url;

        // Only the query before "#": single-page apps keep their own "?..." inside the fragment (#/view?si=1).
        int firstHash = url.IndexOf('#');
        int q = url.IndexOf('?');
        if (q < 0 || (firstHash >= 0 && q > firstHash))
            return url;

        int hash = firstHash;
        string query = hash < 0 ? url[(q + 1)..] : url[(q + 1)..hash];
        string fragment = hash < 0 ? "" : url[hash..];

        var lists = CachedLists(settings);
        var kept = new StringBuilder();
        bool removed = false;

        foreach (var part in query.Split('&'))
        {
            if (part.Length == 0)
                continue;
            int eq = part.IndexOf('=');
            string key = Unescape(eq < 0 ? part : part[..eq]);
            if (IsTracking(key, uri.Host, lists))
            {
                removed = true;
                continue;
            }
            if (kept.Length > 0) kept.Append('&');
            kept.Append(part);
        }

        if (!removed)
            return url;

        return kept.Length == 0
            ? url[..q] + fragment
            : url[..q] + "?" + kept + fragment;
    }
}
