using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Swivurl.Core.Diagnostics;
using Swivurl.Core.Ipc;
using Swivurl.Core.Platform;

namespace Swivurl.App;

public static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["--setup", ..])
            return RunSetup();
        if (args is [AppDialog.Switch, var kind, var text])
            return RunMessage(kind, text);

        Log.Component = "app";
        var request = StartupArgs.Parse(args);

        // Only one app per user session. A second copy (two links clicked while the app was starting)
        // passes its link to the first one and exits before loading any UI.
        using var mutex = new Mutex(initiallyOwned: true, $@"Local\{PipeChannel.PipeName}.app", out bool isFirst);
        if (!isFirst)
        {
            for (int i = 0; i < 30; i++)
            {
                if (PipeChannel.TrySend(request))
                    return 0;
                Thread.Sleep(100); // the first instance may still be starting its pipe
            }
            // Exiting with an error tells the launcher, which then opens the link in a browser instead.
            Log.Warn("Another instance holds the mutex but never answered on the pipe");
            return 1;
        }

        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(p =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            _ = new App(request);
        });
        return 0;
    }

    /// <summary>
    /// The installer's window, started by SwivurlSetup.exe from a temporary copy of the program. It runs
    /// alongside an installed Swivurl (which it closes before copying), so it skips the single-instance check.
    /// </summary>
    private static int RunSetup()
    {
        Log.Component = "setup";
        RunOnly(() => new Views.SetupWindow());
        return Views.SetupWindow.Result;
    }

    /// <summary>A message from the launcher or the setup, next to a running Swivurl or without one.</summary>
    private static int RunMessage(string kind, string text)
    {
        Log.Component = "message";
        RunOnly(() => new Views.MessageWindow(kind, text));
        return Views.MessageWindow.Result;
    }

    private static void RunOnly(Func<Window> window)
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(p =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            _ = new App(new LaunchRequest(), window);
        });
    }
}

internal static class StartupArgs
{
    /// <summary>Arguments the launcher passes: --open URL --source APP --suggest BROWSER_ID --private; also --settings [PAGE] and --tray.</summary>
    public static LaunchRequest Parse(string[] args)
    {
        var request = new LaunchRequest();
        for (int i = 0; i < args.Length; i++)
        {
            string? next = i + 1 < args.Length ? args[i + 1] : null;
            switch (args[i])
            {
                case "--open" when next is not null: request.Url = next; i++; break;
                case "--original" when next is not null: request.OriginalUrl = next; i++; break;
                case "--source" when next is not null: request.SourceApp = next; i++; break;
                case "--changes" when next is not null:
                    if (int.TryParse(next, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int changes))
                        request.Changes = (Swivurl.Core.Routing.LinkChanges)changes;
                    i++;
                    break;
                case "--suggest" when next is not null: request.SuggestedBrowserId = next; i++; break;
                case "--private": request.SuggestedPrivate = true; break;
                case "--settings":
                    request.Command = LaunchRequest.SettingsCommand;
                    if (next is not null && !next.StartsWith("--", StringComparison.Ordinal)) { request.Page = next; i++; }
                    break;
                case "--tray": request.Command = LaunchRequest.TrayCommand; break;
            }
        }
        return request;
    }
}
