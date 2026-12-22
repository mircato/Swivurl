using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Swivurl.App.Services;
using Swivurl.Core.Diagnostics;
using Swivurl.Core.Ipc;

namespace Swivurl.App;

public partial class App : Application
{
    private readonly LaunchRequest _initialRequest;
    private readonly Func<Window>? _onlyWindow;

    public static AppHost Host { get; private set; } = null!;

    /// <param name="onlyWindow">Shows just this window (the installer, a message) instead of starting the app.</param>
    public App(LaunchRequest initialRequest, Func<Window>? onlyWindow = null)
    {
        _initialRequest = initialRequest;
        _onlyWindow = onlyWindow;
        InitializeComponent();
        UnhandledException += (_, e) =>
        {
            Log.Error("Unhandled UI exception", e.Exception);
            // The resident app stays up (links keep working; the failure is in the log). A window
            // on its own must not: whoever started it falls back to a plain dialog when it fails.
            e.Handled = onlyWindow is null;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Error("Unhandled exception", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Error("Unobserved task exception", e.Exception);
            e.SetObserved();
        };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        if (_onlyWindow is not null)
        {
            var window = _onlyWindow();
            window.Closed += (_, _) => Exit();
            window.Activate();
            return;
        }
        Host = new AppHost(DispatcherQueue.GetForCurrentThread());
        Host.Start(_initialRequest);
    }
}
