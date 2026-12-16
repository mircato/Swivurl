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
            e.Handled = true; // keep the resident app alive; the failure is in the log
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
