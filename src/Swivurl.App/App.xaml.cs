using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Swivurl.App.Services;
using Swivurl.Core.Diagnostics;
using Swivurl.Core.Ipc;

namespace Swivurl.App;

public partial class App : Application
{
    private readonly LaunchRequest _initialRequest;
    private readonly bool _setupMode;

    public static AppHost Host { get; private set; } = null!;

    public App(LaunchRequest initialRequest, bool setupMode = false)
    {
        _initialRequest = initialRequest;
        _setupMode = setupMode;
        InitializeComponent();
        UnhandledException += (_, e) =>
        {
            Log.Error("Unhandled UI exception", e.Exception);
            // The resident app stays up (links keep working; the failure is in the log). The installer
            // must not: SwivurlSetup.exe falls back to its plain dialogs when this window fails.
            e.Handled = !setupMode;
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
        if (_setupMode)
        {
            var setup = new Views.SetupWindow();
            setup.Closed += (_, _) => Exit();
            setup.Activate();
            return;
        }
        Host = new AppHost(DispatcherQueue.GetForCurrentThread());
        Host.Start(_initialRequest);
    }
}
