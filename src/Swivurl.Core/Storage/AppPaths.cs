namespace Swivurl.Core.Storage;

public static class AppPaths
{
    /// <summary>Lets tests (and portable installs) redirect all data to one folder.</summary>
    public const string DataDirOverrideVariable = "SWIVURL_DATA_DIR";

    /// <summary>True when data is redirected (tests, captures): the app must not change system-wide state then.</summary>
    public static bool IsRedirected => Override is not null;

    private static string? Override => Environment.GetEnvironmentVariable(DataDirOverrideVariable) is { Length: > 0 } v ? v : null;

    /// <summary>Roaming: settings follow the user.</summary>
    public static string RoamingDir => Override ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Swivurl");

    /// <summary>Local: history and logs stay on this machine.</summary>
    public static string LocalDir => Override ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Swivurl");

    public static string SettingsFile => Path.Combine(RoamingDir, "settings.json");
    public static string HistoryFile => Path.Combine(LocalDir, "history.jsonl");
    public static string LogDir => Path.Combine(LocalDir, "logs");
}
