using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Swivurl.Core.Models;
using Swivurl.Core.Platform;

namespace Swivurl.Core.Migration;

public sealed class ImportReport
{
    public int BrowsersAdded { get; set; }
    public int BrowsersMatched { get; set; }
    public int RulesImported { get; set; }
    public int RewriteRulesImported { get; set; }
    public int FileRulesImported { get; set; }
    public int HistoryImported { get; set; }
    public List<SkippedItem> Skipped { get; } = [];
}

public enum SkipReason { BrowserNotFound, BrowserUnsupported, RewriteMatchesEverything, Scripting, CloudSync }

/// <summary>Something not imported, and why. Data, so the app can say it in the user's language.</summary>
public sealed record SkippedItem(SkipReason Reason, string? Name = null)
{
    public override string ToString() => Reason switch
    {
        SkipReason.BrowserNotFound => $"Rule \"{Name}\": browser not found",
        SkipReason.BrowserUnsupported => $"Browser \"{Name}\" (no longer supported)",
        SkipReason.RewriteMatchesEverything => $"Rewrite rule \"{Name}\": matches every link",
        SkipReason.Scripting => "Scripting is not part of this version",
        _ => "Cloud sync is not part of this version",
    };
}

/// <summary>
/// Reads the old BrowserPicker config.json (%APPDATA%\BrowserPicker) into Swivurl settings.
/// Features that no longer exist (AI inspector, security feeds, cloud sync, scripting) are not
/// imported, and neither are the API keys stored for them.
/// </summary>
public static class LegacyImporter
{
    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BrowserPicker", "config.json");

    public static bool IsAvailable => File.Exists(DefaultPath);

    /// <summary>Merges into <paramref name="target"/>. History entries are returned oldest first for appending.</summary>
    public static ImportReport Import(string json, Settings target, out List<HistoryEntry> history)
    {
        var report = new ImportReport();
        history = [];
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new JsonException("This is not a BrowserPicker settings file.");

        var idMap = ImportBrowsers(root, target, report);
        string? Map(string? oldId) => oldId is not null && idMap.TryGetValue(oldId, out var id) ? id : null;

        // Old evaluation order: advanced rules, then app rules, then URL rules. Keep it.
        foreach (var r in Array(root, "AdvancedRules"))
        {
            if (Map(S(r, "TargetBrowserId")) is not { } browserId) { report.Skipped.Add(new(SkipReason.BrowserNotFound, S(r, "Name"))); continue; }
            var rule = new Rule
            {
                Name = S(r, "Name") ?? "",
                Enabled = B(r, "Enabled", true),
                UrlPattern = NullIfEmpty(S(r, "UrlPattern")),
                PatternKind = B(r, "IsRegex") ? PatternKind.Regex : PatternKind.Auto,
                Days = S(r, "DaysOfWeek") switch { "Workdays" => DayFilter.Workdays, "Weekends" => DayFilter.Weekends, _ => DayFilter.Any },
                StartTime = NullIfEmpty(S(r, "StartTime")),
                EndTime = NullIfEmpty(S(r, "EndTime")),
                TargetBrowserId = browserId,
                OpenPrivate = B(r, "OpenInPrivate"),
            };
            if (NullIfEmpty(S(r, "ProcessName")) is { } proc) rule.SourceApps.Add(proc);
            AddRule(target, rule, report);
        }

        foreach (var r in Array(root, "AppRules"))
        {
            if (Map(S(r, "TargetBrowserId")) is not { } browserId) { report.Skipped.Add(new(SkipReason.BrowserNotFound, S(r, "Name") ?? S(r, "ProcessName"))); continue; }
            AddRule(target, new Rule
            {
                Name = S(r, "Name") ?? S(r, "ProcessName") ?? "",
                Enabled = B(r, "Enabled", true),
                // An empty name would never match; like a missing one, it means any app.
                SourceApps = [S(r, "ProcessName") is { } process && !string.IsNullOrWhiteSpace(process) ? process : "*"],
                TargetBrowserId = browserId,
                OpenPrivate = B(r, "OpenInPrivate"),
            }, report);
        }

        foreach (var r in Array(root, "Rules"))
        {
            if (Map(S(r, "TargetBrowserId")) is not { } browserId) { report.Skipped.Add(new(SkipReason.BrowserNotFound, S(r, "Name"))); continue; }
            AddRule(target, new Rule
            {
                Name = S(r, "Name") ?? "",
                Enabled = B(r, "Enabled", true),
                UrlPattern = NullIfEmpty(S(r, "Pattern")),
                PatternKind = B(r, "IsRegex") ? PatternKind.Regex : PatternKind.Auto,
                TargetBrowserId = browserId,
                OpenPrivate = B(r, "OpenInPrivate"),
            }, report);
        }

        foreach (var r in Array(root, "RewriteRules"))
        {
            string match = S(r, "MatchPattern") ?? "", replace = S(r, "RewritePattern") ?? "";
            if (match.Length == 0 || replace.Length == 0) continue;
            bool isRegex = B(r, "IsRegex", true);
            if (!isRegex && match.Trim('*').Length == 0)
            {
                // "***" would become a rule that rewrites every link.
                report.Skipped.Add(new(SkipReason.RewriteMatchesEverything, S(r, "Name")));
                continue;
            }
            var rule = isRegex
                ? new RewriteRule { Pattern = match, Replacement = replace }
                // Old non-regex rules replaced a substring; the same as a regex.
                : new RewriteRule { Pattern = "^(.*?)" + Regex.Escape(match.Trim('*')) + "(.*)$", Replacement = "$1" + replace.Replace("$", "$$") + "$2" };
            rule.Name = S(r, "Name") ?? "";
            rule.Enabled = B(r, "Enabled", true);
            if (target.RewriteRules.Any(x => x.Pattern == rule.Pattern && x.Replacement == rule.Replacement))
                continue; // imported before
            target.RewriteRules.Add(rule);
            report.RewriteRulesImported++;
        }

        foreach (var r in Array(root, "FileRules"))
        {
            if (string.IsNullOrWhiteSpace(S(r, "TargetAppPath"))) continue;
            if (target.FileRules.Any(x => string.Equals(x.Extensions, S(r, "Extensions") ?? "", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(x.AppPath, S(r, "TargetAppPath"), StringComparison.OrdinalIgnoreCase)))
                continue; // imported before
            target.FileRules.Add(new FileRule
            {
                Name = S(r, "Name") ?? "",
                Enabled = B(r, "Enabled", true),
                Extensions = S(r, "Extensions") ?? "",
                AppPath = S(r, "TargetAppPath")!,
                ExtraArguments = NullIfEmpty(S(r, "CustomArguments")),
            });
            report.FileRulesImported++;
        }

        // Plain settings.
        target.Cleaner.Enabled = B(root, "AutoCleanTracking", target.Cleaner.Enabled);
        AddDistinct(target.Cleaner.ExtraParameters, StringArray(root, "CustomTrackingParameters"));
        AddDistinct(target.Cleaner.DisabledParameters, StringArray(root, "DisabledTrackingParameters"));
        target.General.OpenDirectlyOnRuleMatch = B(root, "DirectLaunchOnRuleMatch", target.General.OpenDirectlyOnRuleMatch);
        target.General.KeepRunningInTray = B(root, "EnableTrayIcon", target.General.KeepRunningInTray);
        target.General.LaunchAtStartup = B(root, "LaunchAtStartup", target.General.LaunchAtStartup);
        target.General.ExpandShortLinks = B(root, "AutoUnshorten", target.General.ExpandShortLinks);
        target.History.Enabled = B(root, "EnableHistory", target.History.Enabled);
        if (Map(S(root, "DefaultBrowserId")) is { } fallback) target.FallbackBrowserId = fallback;
        target.Appearance.Theme = S(root, "Theme") switch { "Light" => ThemeMode.Light, "Dark" => ThemeMode.Dark, _ => target.Appearance.Theme };
        target.Appearance.Backdrop = S(root, "BackdropType") switch
        {
            "Mica" => BackdropKind.Mica, "MicaAlt" => BackdropKind.MicaAlt, "Acrylic" => BackdropKind.Acrylic, "Solid" => BackdropKind.None,
            _ => target.Appearance.Backdrop,
        };
        if (S(root, "Language") is "ar" or "en") target.Appearance.Language = S(root, "Language")!;

        foreach (var h in Array(root, "History"))
        {
            if (S(h, "Url") is not { Length: > 0 } url) continue;
            history.Add(new HistoryEntry
            {
                Url = url,
                SourceApp = NullIfEmpty(S(h, "SourceApp")),
                Target = NullIfEmpty(S(h, "LaunchedBrowserName")),
                Time = DateTimeOffset.TryParse(S(h, "Timestamp"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var t) ? t : DateTimeOffset.MinValue,
            });
        }
        history = [.. history.OrderBy(h => h.Time)];
        report.HistoryImported = history.Count;

        if (Has(root, "Scripting") && B(root.GetProperty("Scripting"), "Enabled")) report.Skipped.Add(new(SkipReason.Scripting));
        if (Has(root, "CloudSync") && B(root.GetProperty("CloudSync"), "Enabled")) report.Skipped.Add(new(SkipReason.CloudSync));
        return report;
    }

    /// <summary>Old browsers are matched to already-detected ones by executable and profile, so nothing is listed twice.</summary>
    private static Dictionary<string, string> ImportBrowsers(JsonElement root, Settings target, ImportReport report)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var old = Array(root, "Browsers").OrderBy(b => I(b, "SortOrder")).ToList();

        foreach (var b in old)
        {
            string? oldId = S(b, "Id");
            string path = S(b, "ExecutablePath") ?? "";
            if (oldId is null || path.Length == 0) continue;
            if (BrowserDetector.IsIgnored(path)) { report.Skipped.Add(new(SkipReason.BrowserUnsupported, S(b, "Name"))); continue; }
            string? profile = NullIfEmpty(S(b, "ProfileName"));

            var existing = target.Browsers.FirstOrDefault(e =>
                e.ExecutablePath.Equals(path, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(e.Profile, profile, StringComparison.OrdinalIgnoreCase));

            if (existing is null)
            {
                existing = new BrowserEntry
                {
                    Id = target.Browsers.Any(e => e.Id == oldId) ? Guid.NewGuid().ToString("N") : oldId,
                    ExecutablePath = path,
                    Profile = profile,
                    IsCustom = B(b, "IsCustom"),
                    IsInstalled = File.Exists(path),
                };
                target.Browsers.Add(existing);
                report.BrowsersAdded++;
            }
            else if (map.ContainsValue(existing.Id))
            {
                // Old versions could list the same executable several times under wrong names
                // ("Firefox" → msedge.exe). The first entry decides; duplicates only keep their rules working.
                map[oldId] = existing.Id;
                continue;
            }
            else
            {
                report.BrowsersMatched++;
            }

            // The user's choices from the old app win over detected defaults.
            if (NullIfEmpty(S(b, "Name")) is { } name) existing.Name = name;
            existing.Hidden = B(b, "IsHidden");
            existing.ExtraArguments = NullIfEmpty(S(b, "CustomArguments")) ?? existing.ExtraArguments;
            existing.PrivateArgument = NullIfEmpty(S(b, "PrivateWindowArgument")) ?? existing.PrivateArgument;
            map[oldId] = existing.Id;
        }

        // Keep the old order for imported browsers, newly detected ones after them.
        var order = old.Select(b => S(b, "Id")).Where(id => id is not null && map.ContainsKey(id)).Select(id => map[id!]).Distinct().ToList();
        var sorted = target.Browsers.OrderBy(e => { int i = order.IndexOf(e.Id); return i < 0 ? int.MaxValue : i; }).ToList();
        target.Browsers.Clear();
        target.Browsers.AddRange(sorted);
        return map;
    }

    // ---- tolerant JSON helpers (old files were hand-editable and grew over many versions) ----

    private static bool Has(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind != JsonValueKind.Null;

    private static IEnumerable<JsonElement> Array(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object) : [];

    private static List<string> StringArray(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
            ? [.. v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!)]
            : [];

    private static string? S(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool B(JsonElement e, string name, bool fallback = false) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : fallback;

    private static int I(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int i) ? i : 0;

    /// <summary>Adds a rule unless the same one is there already (the same file imported twice).</summary>
    private static void AddRule(Settings target, Rule rule, ImportReport report)
    {
        bool same = target.Rules.Any(x =>
            x.Name == rule.Name && x.UrlPattern == rule.UrlPattern && x.PatternKind == rule.PatternKind &&
            x.TargetBrowserId == rule.TargetBrowserId && x.OpenPrivate == rule.OpenPrivate && x.Days == rule.Days &&
            x.StartTime == rule.StartTime && x.EndTime == rule.EndTime &&
            x.SourceApps.SequenceEqual(rule.SourceApps, StringComparer.OrdinalIgnoreCase));
        if (same)
            return;
        target.Rules.Add(rule);
        report.RulesImported++;
    }

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static void AddDistinct(List<string> target, IEnumerable<string> values)
    {
        foreach (var v in values)
            if (!target.Contains(v, StringComparer.OrdinalIgnoreCase)) target.Add(v);
    }
}
