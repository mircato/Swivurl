using System.Diagnostics;
using Swivurl.Core.Diagnostics;

namespace Swivurl.Core.Platform;

/// <summary>
/// Messages of the launcher and the setup in the look of the app: they have no UI framework, so they start
/// Swivurl.App.exe --message for one window and read its exit code. When that cannot run, the same text
/// is shown by <see cref="NativeDialog"/>, so a message is never lost.
/// </summary>
public static class AppDialog
{
    public const string Switch = "--message";
    public const string Uninstall = "uninstall", Info = "info", Error = "error";

    /// <summary>Exit codes no crash or older version returns, so anything else means "not shown".</summary>
    public const int Confirmed = 110, Dismissed = 111;

    private static readonly TimeSpan WindowTimeout = TimeSpan.FromSeconds(10);

    /// <summary>True when the question was answered with yes. Info and errors only need closing.</summary>
    public static bool Show(string appPath, string kind, string text)
    {
        if (!NativeDialog.IsSilent && Run(appPath, kind, text) is { } answer)
            return answer == Confirmed;

        switch (kind)
        {
            case Uninstall: return NativeDialog.Confirm(text);
            case Info: NativeDialog.Info(text); return false;
            default: NativeDialog.Error(text); return false;
        }
    }

    private static int? Run(string appPath, string kind, string text)
    {
        if (!File.Exists(appPath))
            return null;
        try
        {
            var psi = new ProcessStartInfo(appPath) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(appPath) };
            psi.ArgumentList.Add(Switch);
            psi.ArgumentList.Add(kind);
            psi.ArgumentList.Add(text);
            using var process = Process.Start(psi);
            if (process is null)
                return null;

            // Reading the message may take any time, but a window that never appears must not keep it hidden.
            var waited = Stopwatch.StartNew();
            while (!process.WaitForExit(100))
            {
                process.Refresh();
                if (process.MainWindowHandle != 0)
                    break;
                if (waited.Elapsed > WindowTimeout)
                {
                    Log.Warn("The message window did not appear; using a plain dialog");
                    process.Kill();
                    return null;
                }
            }
            process.WaitForExit();
            if (process.ExitCode is Confirmed or Dismissed)
                return process.ExitCode;
            Log.Warn($"The message window exited with {process.ExitCode}; using a plain dialog");
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Error("The message window could not be used", ex);
        }
        return null;
    }
}
