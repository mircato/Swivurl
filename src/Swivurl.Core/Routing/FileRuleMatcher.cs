using Swivurl.Core.Models;

namespace Swivurl.Core.Routing;

public static class FileRuleMatcher
{
    public static FileRule? Find(string url, IEnumerable<FileRule> rules)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return null;

        string path = Uri.UnescapeDataString(uri.AbsolutePath);

        foreach (var rule in rules)
        {
            if (!rule.Enabled || string.IsNullOrWhiteSpace(rule.AppPath))
                continue;

            foreach (var ext in Extensions(rule.Extensions))
                if (path.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
                    return rule;
        }
        return null;
    }

    /// <summary>
    /// "pdf", ".pdf" and "*.pdf" all mean ".pdf". Entries with nothing after the dot ("." or "*") are
    /// dropped: they would match any link whose path ends in a dot, or every link.
    /// </summary>
    public static IEnumerable<string> Extensions(string list)
    {
        foreach (var raw in list.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string ext = raw.TrimStart('*').TrimStart('.');
            if (ext.Length == 0 || ext.Contains('/') || ext.Contains('\\') || ext.Contains('*'))
                continue;
            yield return "." + ext;
        }
    }
}
