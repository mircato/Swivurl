using Swivurl.Core.Launching;
using Swivurl.Core.Models;

namespace Swivurl.Core.Routing;

/// <summary>
/// Decides whether copied text is a link worth offering to open. Only text that is one web link and
/// nothing else counts: a paragraph that contains a link, a file path or a password does not.
/// </summary>
public static class CopiedLink
{
    /// <summary>Longer text is a document, not a link someone means to open.</summary>
    private const int MaxLength = 4096;

    /// <summary>The link to offer, or null. "www.example.com" counts too and becomes https://.</summary>
    public static string? Find(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxLength)
            return null;
        string link = text.Trim();
        if (link.Any(char.IsWhiteSpace))
            return null;

        if (link.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
            link = "https://" + link;

        if (!Uri.TryCreate(link, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return null;

        // "https://x" with no dot is almost always a typo or a placeholder; localhost is the exception.
        if (!uri.IsLoopback && !uri.Host.Contains('.'))
            return null;

        // Sign-in links carry a password in the link itself; offering them would put it on screen.
        if (uri.UserInfo.Length > 0)
            return null;

        return link;
    }

    /// <summary>
    /// True when the program the link was copied in is a browser: one Swivurl knows by name, or one in the
    /// user's list (a browser added by hand has its own name).
    /// </summary>
    public static bool IsFromBrowser(string? sourceApp, IEnumerable<BrowserEntry> browsers)
    {
        if (string.IsNullOrEmpty(sourceApp))
            return false;
        if (BrowserKind.IsKnownName(sourceApp))
            return true;
        foreach (var browser in browsers)
        {
            if (string.Equals(Path.GetFileNameWithoutExtension(browser.ExecutablePath), sourceApp, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }
}
