using System.Runtime.InteropServices;

namespace Swivurl.Launcher;

internal static partial class Foreground
{
    /// <summary>
    /// Windows only lets the process that received the click bring a window to the front. The launcher
    /// is that process, so it passes the right on before handing the link to the app; otherwise the
    /// picker could open behind the app the user clicked in.
    /// </summary>
    public static void AllowAnyProcess() => AllowSetForegroundWindow(-1 /* ASFW_ANY */);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AllowSetForegroundWindow(int processId);
}
