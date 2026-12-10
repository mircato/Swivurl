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
    /// Never throws for a missing or unreadable file: the user would rather get defaults than a crash
    /// when clicking a link. A corrupt file is kept aside (settings.json.corrupt-*) instead of overwritten.
    /// </summary>
    public Settings Load()
    {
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
            return new Settings();
        }

        try
        {
            var settings = Deserialize(json);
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

    public void Save(Settings settings)
    {
        settings.SchemaVersion = Settings.CurrentSchemaVersion;
        AtomicFile.WriteAllText(FilePath, Serialize(settings));
    }

    public static string Serialize(Settings settings) =>
        JsonSerializer.Serialize(settings, SwivurlJsonContext.Default.Settings);

    public static Settings Deserialize(string json) =>
        JsonSerializer.Deserialize(json, SwivurlJsonContext.Default.Settings) ?? new Settings();

    /// <summary>For importing an exported file: parses and upgrades it. Throws <see cref="JsonException"/> if invalid.</summary>
    public static Settings ParseExported(string json)
    {
        var settings = Deserialize(json);
        if (settings.SchemaVersion > Settings.CurrentSchemaVersion)
            throw new JsonException($"This file comes from a newer Swivurl (settings version {settings.SchemaVersion}).");
        SettingsMigrator.Migrate(settings);
        return settings;
    }

    private void TryQuarantine()
    {
        try
        {
            File.Copy(FilePath, $"{FilePath}.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}", overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not back up corrupt settings: {ex.Message}");
        }
    }
}
