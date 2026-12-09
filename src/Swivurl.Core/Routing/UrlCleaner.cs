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
    ];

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
    public static string Clean(string url, CleanerSettings settings)
    {
        if (!settings.Enabled || !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return url;

        int q = url.IndexOf('?');
        if (q < 0)
            return url;

        int hash = url.IndexOf('#', q);
        string query = hash < 0 ? url[(q + 1)..] : url[(q + 1)..hash];
        string fragment = hash < 0 ? "" : url[hash..];

        var active = ActiveParameters(settings);
        var kept = new StringBuilder();
        bool removed = false;

        foreach (var part in query.Split('&'))
        {
            if (part.Length == 0)
                continue;
            int eq = part.IndexOf('=');
            string key = Uri.UnescapeDataString(eq < 0 ? part : part[..eq]);
            if (active.Contains(key))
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
