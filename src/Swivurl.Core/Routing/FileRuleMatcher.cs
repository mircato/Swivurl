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

            foreach (var raw in rule.Extensions.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries))
            {
                string ext = raw.StartsWith('.') ? raw : "." + raw;
                if (path.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
                    return rule;
            }
        }
        return null;
    }
}
