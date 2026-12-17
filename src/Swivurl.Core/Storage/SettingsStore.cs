using System.Text.Json;
using Swivurl.Core.Diagnostics;
using Swivurl.Core.Models;

namespace Swivurl.Core.Storage;

public sealed class SettingsStore(string path)
{
    public static SettingsStore Default => new(AppPaths.SettingsFile);

    public string FilePath { get; } = path;

    public bool Exists => File.Exists(FilePath);

    /// <summary>
    /// The last <see cref="Load"/> found the file but could not read it (locked, access denied), so it
    /// returned defaults. Whoever saves next must not write those defaults over the user's real settings.
    /// </summary>
    public bool LastLoadFailed { get; private set; }

    /// <summary>
    /// Never throws for a missing or unreadable file: the user would rather get defaults than a crash
    /// when clicking a link. A corrupt file is kept aside (settings.json.corrupt-*) instead of overwritten.
    /// </summary>
    public Settings Load()
    {
        LastLoadFailed = false;
        if (!File.Exists(FilePath))
            return new Settings();

        string json;
        try
        {
            json = AtomicFile.RetryOnSharingViolation(() => File.ReadAllText(FilePath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("Could not read settings, using defaults", ex);
            LastLoadFailed = true;
            return new Settings();
        }

        try
        {
            var settings = Deserialize(json);
            if (settings.SchemaVersion > Settings.CurrentSchemaVersion)
                KeepNewerCopy(settings.SchemaVersion);
            SettingsMigrator.Migrate(settings);
            return settings;
        }
        catch (JsonException ex)
        {
            Log.Error("Settings file is not valid JSON; keeping a copy and using defaults", ex);
            TryQuarantine();
            return new Settings();
        }
    }

    public void Save(Settings settings) => SaveSerialized(Snapshot(settings));

    /// <summary>The text <see cref="Save"/> would write. Taken on the thread that owns the settings.</summary>
    public static string Snapshot(Settings settings)
    {
        settings.SchemaVersion = Settings.CurrentSchemaVersion;
        return Serialize(settings);
    }

    /// <summary>Writes a <see cref="Snapshot"/>; safe from any thread.</summary>
    public void SaveSerialized(string json)
    {
        AtomicFile.WriteAllText(FilePath, json);
        LastLoadFailed = false;
    }

    /// <summary>Copies the current file to settings.json.&lt;reason&gt;-&lt;time&gt;. False if it could not.</summary>
    public bool TryBackup(string reason)
    {
        try
        {
            File.Copy(FilePath, $"{FilePath}.{reason}-{DateTime.Now:yyyyMMdd-HHmmss}", overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not back up settings: {ex.Message}");
            return false;
        }
    }

    public static string Serialize(Settings settings) =>
        JsonSerializer.Serialize(settings, SwivurlJsonContext.Default.Settings);

    public static Settings Deserialize(string json) =>
        JsonSerializer.Deserialize(json, SwivurlJsonContext.Default.Settings) ?? new Settings();

    /// <summary>For importing an exported file: parses and upgrades it. Throws <see cref="JsonException"/> if invalid.</summary>
    public static Settings ParseExported(string json)
    {
        // Every field has a default, so any JSON object ("{}", another program's config) would read as empty
        // settings, and importing it would wipe the user's rules. An export always has these.
        using (var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }))
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("schemaVersion", out var version) || version.ValueKind != JsonValueKind.Number ||
                !(root.TryGetProperty("browsers", out _) || root.TryGetProperty("rules", out _)))
                throw new JsonException("This is not a Swivurl settings file.");
        }
        var settings = JsonSerializer.Deserialize(json, SwivurlJsonContext.Default.Settings)
            ?? throw new JsonException("The file is empty.");
        if (settings.SchemaVersion > Settings.CurrentSchemaVersion)
            throw new JsonException($"This file comes from a newer Swivurl (settings version {settings.SchemaVersion}).");
        SettingsMigrator.Migrate(settings);
        return settings;
    }

    /// <summary>
    /// The file was written by a newer Swivurl (the user went back to an older version). This version
    /// keeps what it understands and saves without the rest, so a copy of the newer file is kept first,
    /// once, for going forward again.
    /// </summary>
    private void KeepNewerCopy(int version)
    {
        string copy = $"{FilePath}.from-version-{version}";
        if (File.Exists(copy))
            return;
        try
        {
            File.Copy(FilePath, copy);
            Log.Warn($"Settings come from a newer Swivurl (version {version}); kept a copy before saving");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not keep a copy of newer settings: {ex.Message}");
        }
    }

    /// <summary>
    /// Moves the corrupt file aside, so the next load starts clean instead of making another copy for
    /// every link clicked, and the next save does not overwrite the only copy.
    /// </summary>
    private void TryQuarantine()
    {
        try
        {
            File.Move(FilePath, $"{FilePath}.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}", overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not back up corrupt settings: {ex.Message}");
        }
    }
}
