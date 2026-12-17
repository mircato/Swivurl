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
        // ...and so can entries inside them ("rules": [null]).
        settings.Browsers.RemoveAll(b => b is null);
        settings.Rules.RemoveAll(r => r is null);
        settings.RewriteRules.RemoveAll(r => r is null);
        settings.FileRules.RemoveAll(r => r is null);
        foreach (var rule in settings.Rules)
            rule.SourceApps ??= [];
        // The settings page allows 10 to 5000. A hand-written 0 would stop the history file from ever being
        // compacted, and a negative number would hide the history.
        settings.History.MaxEntries = Math.Clamp(settings.History.MaxEntries, 10, 5000);

        // The Zoom template before 2.0.2 only found the password when it was the first parameter.
        foreach (var rule in settings.RewriteRules)
            if (rule.Pattern == Routing.UrlRewriter.OldZoomPattern)
                rule.Pattern = Routing.UrlRewriter.ZoomPattern;
    }
}
