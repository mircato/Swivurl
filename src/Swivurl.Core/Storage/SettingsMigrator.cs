using Swivurl.Core.Models;

namespace Swivurl.Core.Storage;

/// <summary>Upgrades settings written by older versions. Add a step here whenever the schema version is bumped.</summary>
internal static class SettingsMigrator
{
    public static void Migrate(Settings settings)
    {
        // Version 1 is the first schema; nothing to upgrade yet.
        // Example for the future:
        //   if (settings.SchemaVersion < 2) { ...; settings.SchemaVersion = 2; }

        // Lists can be null if a user hand-edited the file and wrote "rules": null.
        settings.Browsers ??= [];
        settings.Rules ??= [];
        settings.RewriteRules ??= [];
        settings.FileRules ??= [];
        settings.Cleaner ??= new();
        settings.Cleaner.ExtraParameters ??= [];
        settings.Cleaner.DisabledParameters ??= [];
        settings.History ??= new();
        settings.Appearance ??= new();
        settings.General ??= new();
        foreach (var rule in settings.Rules)
            rule.SourceApps ??= [];
    }
}
