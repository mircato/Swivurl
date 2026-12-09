using System.Text;

namespace Swivurl.Core.Launching;

public static class CommandLine
{
    /// <summary>
    /// Quotes one argument so CommandLineToArgvW (and the C runtime) reads it back unchanged:
    /// embedded quotes are escaped and backslashes before a quote are doubled.
    /// Every argument Swivurl builds goes through here. The old FileRouter skipped this, which let a
    /// link containing a quote inject extra arguments into the target app.
    /// </summary>
    public static string Quote(string value)
    {
        if (value.Length > 0 && value.AsSpan().IndexOfAny(" \t\n\v\"") < 0)
            return value;

        var sb = new StringBuilder(value.Length + 2).Append('"');
        int backslashes = 0;
        foreach (char c in value)
        {
            if (c == '\\')
            {
                backslashes++;
                continue;
            }
            if (c == '"')
            {
                sb.Append('\\', backslashes * 2 + 1).Append('"');
            }
            else
            {
                sb.Append('\\', backslashes).Append(c);
            }
            backslashes = 0;
        }
        return sb.Append('\\', backslashes * 2).Append('"').ToString();
    }

    public static string Join(IEnumerable<string?> parts) =>
        string.Join(' ', parts.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()));
}
