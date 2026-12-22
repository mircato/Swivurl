using System.Diagnostics;
using System.Reflection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Swivurl.App.Services;
using Swivurl.Core.Diagnostics;
using Swivurl.Core.Platform;
using Swivurl.Core.Storage;
using static Swivurl.App.Services.Strings;

namespace Swivurl.App.Views;

/// <summary>
/// The installer's window. SwivurlSetup.exe unpacks the program into a temporary folder and starts
/// Swivurl.App.exe --setup from there, so this window looks like the app and costs no extra download.
/// It installs from the folder it runs in. The result goes back to SwivurlSetup.exe as the exit code.
/// </summary>
internal sealed partial class SetupWindow : DialogWindow
{
    public const int Installed = 0, Cancelled = 1, Failed = 3;

    /// <summary>Exit code for SwivurlSetup.exe: <see cref="Installed"/>, <see cref="Cancelled"/> or <see cref="Failed"/>.</summary>
    public static int Result { get; private set; } = Cancelled;

    private readonly Installer _installer = Installer.ForCurrentUser();
    private readonly bool _upgrade, _reinstall;
    private readonly string _version;
    private bool _busy;

    public SetupWindow()
    {
        _upgrade = _installer.IsInstalled;
        _version = typeof(SetupWindow).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "?";
        _reinstall = _upgrade && _installer.InstalledVersion == _version;

        BuildFrame(T("Swivurl Setup", "تثبيت Swivurl"), 620, 520);
        AppWindow.Closing += (_, e) => e.Cancel = _busy; // the files are half copied; let it finish

        ShowWelcome();
    }

    // ---------------- pages ----------------

    private void ShowWelcome()
    {
        var startup = new CheckBox { Content = T("Start Swivurl with Windows", "تشغيل Swivurl مع Windows"), IsChecked = true };
        var desktop = new CheckBox { Content = T("Add a shortcut to the desktop", "إضافة اختصار على سطح المكتب"), IsChecked = false };

        var body = new StackPanel { Spacing = 18 };
        body.Children.Add(Header(
            _reinstall ? T($"Reinstall Swivurl {_version}", $"إعادة تثبيت Swivurl {_version}")
            : _upgrade ? T($"Update Swivurl to {_version}", $"تحديث Swivurl إلى {_version}") : T("Install Swivurl", "تثبيت Swivurl"),
            _upgrade ? T("Your browsers, rules and history stay as they are.", "ستبقى متصفحاتك وقواعدك وسجلك كما هي.")
                     : T("Every link, in the right browser.", "كل رابط في المتصفح المناسب.")));

        var where = new StackPanel { Spacing = 4 };
        where.Children.Add(new TextBlock { Text = T("Installed for you only. No administrator rights needed.", "يُثبَّت لك وحدك، ولا يحتاج صلاحيات المسؤول."), TextWrapping = TextWrapping.Wrap });
        where.Children.Add(new TextBlock
        {
            Text = _installer.InstallDir,
            FlowDirection = FlowDirection.LeftToRight,
            HorizontalAlignment = Strings.IsRightToLeft ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            FontSize = 12,
            Style = Secondary,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        body.Children.Add(Card(where));

        if (!_upgrade)
        {
            var options = new StackPanel { Spacing = 2 };
            options.Children.Add(startup);
            options.Children.Add(new TextBlock
            {
                Text = T("Waits quietly in the notification area, so the first link opens instantly.", "ينتظر بهدوء في منطقة الإشعارات، فيُفتح أول رابط فورًا."),
                FontSize = 12, Style = Secondary, Margin = new Thickness(28, -4, 0, 8), TextWrapping = TextWrapping.Wrap,
            });
            options.Children.Add(desktop);
            body.Children.Add(Card(options));
        }

        var install = Accent(_reinstall ? T("Reinstall", "إعادة التثبيت") : _upgrade ? T("Update", "تحديث") : T("Install", "تثبيت"));
        install.Click += (_, _) => _ = InstallAsync(startup.IsChecked == true, desktop.IsChecked == true);
        var cancel = new Button { Content = Strings.Cancel, MinWidth = 110 };
        cancel.Click += (_, _) => Finish(Cancelled);
        Show(body, cancel, install);
        install.Focus(FocusState.Programmatic);
    }

    private async Task InstallAsync(bool startWithWindows, bool desktopShortcut)
    {
        _busy = true;
        var bar = new ProgressBar { Maximum = 1, Height = 6 };
        var status = new TextBlock { Text = T("Preparing…", "جارٍ التحضير…"), Style = Secondary };
        var body = new StackPanel { Spacing = 18 };
        body.Children.Add(Header(_upgrade ? T("Updating Swivurl…", "جارٍ تحديث Swivurl…") : T("Installing Swivurl…", "جارٍ تثبيت Swivurl…"), null));
        var progress = new StackPanel { Spacing = 10 };
        progress.Children.Add(bar);
        progress.Children.Add(status);
        body.Children.Add(Card(progress));
        Show(body);

        void Step(string text, double value) => DispatcherQueue.TryEnqueue(() => { status.Text = text; bar.Value = value; });
        try
        {
            string source = AppContext.BaseDirectory;
            await Task.Run(() =>
            {
                Log.Info($"{(_upgrade ? "Updating" : "Installing")} {_version} into {_installer.InstallDir} (setup window)");
                Step(T("Closing Swivurl if it is running…", "جارٍ إغلاق Swivurl إن كان يعمل…"), 0.02);
                _installer.StopRunningCopies(TimeSpan.FromSeconds(5));

                string copying = T("Copying files…", "جارٍ نسخ الملفات…");
                var last = DateTime.MinValue;
                _installer.InstallFiles(source, new InlineProgress(p =>
                {
                    if ((DateTime.UtcNow - last).TotalMilliseconds < 50 && p < 1) return; // keep the UI queue short
                    last = DateTime.UtcNow;
                    Step(copying, 0.05 + p * 0.85);
                }));

                Step(T("Adding Swivurl to Windows…", "جارٍ إضافة Swivurl إلى Windows…"), 0.93);
                _installer.CreateShortcut();
                _installer.WriteUninstallEntry(_version);
                if (!AppPaths.IsRedirected)
                    BrowserRegistration.Register(_installer.LauncherPath); // listed as a browser; the user still picks the default

                if (!_upgrade)
                {
                    if (desktopShortcut)
                        _installer.CreateDesktopShortcut();
                    // The choice made now wins over one saved by an earlier installation (settings survive
                    // uninstalling): unticking the box must not leave Swivurl starting with Windows.
                    var store = SettingsStore.Default;
                    var settings = store.Load();
                    if (!store.LastLoadFailed && settings.General.LaunchAtStartup != startWithWindows)
                    {
                        settings.General.LaunchAtStartup = startWithWindows;
                        if (startWithWindows)
                            settings.General.KeepRunningInTray = true; // starting with Windows means staying in the tray
                        store.Save(settings);
                    }
                    if (!AppPaths.IsRedirected)
                        StartupRegistration.ForCurrentUser().Set(startWithWindows, _installer.AppPath);
                }
                Step(T("Done", "تم"), 1);
                Log.Info("Setup finished");
            });
            _busy = false;
            Result = Installed;
            ShowDone();
        }
        catch (Exception ex)
        {
            Log.Error("Setup failed", ex);
            _busy = false;
            Result = Failed;
            ShowError(Strings.Reason(ex));
        }
    }

    private void ShowDone()
    {
        var open = new CheckBox { Content = T("Open Swivurl now", "فتح Swivurl الآن"), IsChecked = true };
        var body = new StackPanel { Spacing = 18 };
        body.Children.Add(Header(
            _upgrade && !_reinstall ? T($"Swivurl is updated to {_version}", $"تم تحديث Swivurl إلى {_version}") : T("Swivurl is installed", "تم تثبيت Swivurl"),
            _upgrade ? T("Everything you set up is still there.", "كل ما ضبطته ما زال كما هو.")
                     : T("One last step: make it your default browser. Swivurl shows you how when it opens.",
                         "خطوة أخيرة: اجعله متصفحك الافتراضي. سيوضح لك Swivurl ذلك عند فتحه."),
            done: true));
        body.Children.Add(Card(open));

        var finish = Accent(T("Finish", "إنهاء"));
        finish.Click += (_, _) =>
        {
            if (open.IsChecked == true)
                StartInstalledApp();
            Finish(Installed);
        };
        Show(body, finish);
        finish.Focus(FocusState.Programmatic);
    }

    private void ShowError(string message)
    {
        var body = new StackPanel { Spacing = 18 };
        body.Children.Add(Header(T("Swivurl could not be installed", "تعذر تثبيت Swivurl"), message, error: true));
        body.Children.Add(Card(new TextBlock
        {
            Text = T("Your settings are safe, but Swivurl may be only partly installed. Close other copies of Swivurl and run the setup again: it finishes or repairs the installation. The details are in the log.",
                     "إعداداتك محفوظة، لكن قد يكون Swivurl مثبتًا جزئيًا. أغلق أي نسخة أخرى من Swivurl وشغّل برنامج التثبيت مرة أخرى: سيكمل التثبيت أو يصلحه. التفاصيل موجودة في السجل التقني."),
            TextWrapping = TextWrapping.Wrap,
        }));
        var close = Accent(Strings.Close);
        close.Click += (_, _) => Finish(Failed);
        Show(body, close);
    }

    private void StartInstalledApp()
    {
        try { Process.Start(new ProcessStartInfo(_installer.AppPath) { UseShellExecute = false, WorkingDirectory = _installer.InstallDir })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception ex) { Log.Error("Could not start Swivurl after setup", ex); }
    }

    private void Finish(int result)
    {
        Result = result;
        Close();
        Application.Current.Exit();
    }

    /// <summary>Reports on the copying thread; the callback posts to the UI itself.</summary>
    private sealed class InlineProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}
