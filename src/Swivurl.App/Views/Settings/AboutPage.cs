using System.Diagnostics;
using System.Reflection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Swivurl.App.Services;
using Swivurl.Core.Diagnostics;
using Swivurl.Core.Platform;
using Swivurl.Core.Storage;
using Swivurl.Core.Updates;
using static Swivurl.App.Services.Strings;

namespace Swivurl.App.Preferences;

internal static class AboutPage
{
    public static UIElement Build(SettingsWindow w)
    {
        var page = Ui.Column(4);
        string version = typeof(AboutPage).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "?";

        page.Children.Add(Ui.Card("Swivurl",
            T($"Version {version}  ·  .NET {Environment.Version}  ·  WinUI 3", $"الإصدار {version}  ·  .NET {Environment.Version}  ·  WinUI 3"),
            ""));

        if (UpdateChecker.IsAvailable)
            AddUpdates(w, page);

        page.Children.Add(Ui.Section(T("Files", "الملفات")));
        page.Children.Add(Ui.Card(T("Settings file", "ملف الإعدادات"), null, "",
            Ui.Button(T("Open folder", "فتح المجلد"), () => OpenFolder(AppPaths.RoamingDir))));
        page.Children.Add(Ui.Card(T("Logs", "السجلات التقنية"), T("Attach these when reporting a problem.", "أرفقها عند الإبلاغ عن مشكلة."), "",
            Ui.Button(T("Open folder", "فتح المجلد"), () => OpenFolder(AppPaths.LogDir))));

        page.Children.Add(Ui.Section(T("Uninstall", "إلغاء التثبيت")));
        page.Children.Add(Ui.Card(
            T("Remove Swivurl from Windows", "إزالة Swivurl من Windows"),
            T("Unregisters it as a browser and removes the startup entry. Your settings are kept.", "يلغي تسجيله كمتصفح ويحذف التشغيل التلقائي. تبقى إعداداتك."),
            "",
            Ui.Button(T("Remove", "إزالة"), async () =>
            {
                if (!await w.ConfirmAsync(T("Remove Swivurl from Windows?", "إزالة Swivurl من Windows؟"),
                        T("Pick another default browser in Windows Settings afterwards.", "اختر متصفحًا افتراضيًا آخر من إعدادات Windows بعد ذلك."), T("Remove", "إزالة")))
                    return;
                try
                {
                    if (!AppPaths.IsRedirected)
                    {
                        BrowserRegistration.Unregister();
                        StartupRegistration.ForCurrentUser().Set(false, AppHost.AppPath);
                    }
                    w.Settings.General.LaunchAtStartup = false;
                    w.Save();
                    w.Notify(T("Swivurl was removed from Windows.", "تمت إزالة Swivurl من Windows."));
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
                {
                    Log.Error("Unregister failed", ex);
                    w.Notify(ex.Message, InfoBarSeverity.Error);
                }
            })));
        return page;
    }

    /// <summary>
    /// Redraws only the update status card of the open About page. The host calls this after a check, so
    /// the rest of the page (the automatic-check toggle among it) is not rebuilt and does not flicker.
    /// Null when the About page is not showing.
    /// </summary>
    public static Action? RedrawUpdateStatus { get; private set; }

    private static void AddUpdates(SettingsWindow w, StackPanel page)
    {
        page.Children.Add(Ui.Section(T("Updates", "التحديثات")));
        var slot = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch };
        void Redraw() => slot.Content = UpdateStatus(w);
        Redraw();
        RedrawUpdateStatus = Redraw;
        slot.Unloaded += (_, _) => { if (RedrawUpdateStatus == Redraw) RedrawUpdateStatus = null; };
        page.Children.Add(slot);

        page.Children.Add(Ui.Card(
            T("Check for updates automatically", "البحث عن تحديثات تلقائيًا"),
            T("Once a day. Only the release page is contacted; updates are installed when you choose.", "مرة يوميًا. يتصل بصفحة الإصدارات فقط، ولا يُثبَّت أي تحديث إلا عندما تختار."),
            "\uE823",
            Ui.Toggle(w.Settings.General.CheckForUpdates, on => { w.Settings.General.CheckForUpdates = on; w.Save(); })));
    }

    private static UIElement UpdateStatus(SettingsWindow w)
    {
        var host = w.Host;
        if (host.AvailableUpdate is { } update)
        {
            var progress = new ProgressBar { Width = 160, Maximum = 1, Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center };
            Button? install = null;
            install = Ui.Button(T("Update now", "تحديث الآن"), async () =>
            {
                install!.IsEnabled = false;
                progress.Visibility = Visibility.Visible;
                try
                {
                    await host.InstallUpdateAsync(update, new Progress<double>(v => progress.Value = v));
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException or OperationCanceledException or System.ComponentModel.Win32Exception)
                {
                    Log.Error("Update failed", ex);
                    w.Notify(T($"The update could not be installed: {ex.Message}", $"تعذر تثبيت التحديث: {ex.Message}"), InfoBarSeverity.Error);
                    install.IsEnabled = true;
                    progress.Visibility = Visibility.Collapsed;
                }
            }, "\uE896", accent: true);

            var actions = Ui.Row(progress);
            actions.Spacing = 8;
            if (Uri.TryCreate(update.PageUrl, UriKind.Absolute, out var page_) && page_.Scheme == Uri.UriSchemeHttps)
                actions.Children.Add(new HyperlinkButton { Content = T("What's new", "ما الجديد"), NavigateUri = page_ });
            actions.Children.Add(install);

            return Ui.Card(
                T($"Version {update.Version} is available", $"الإصدار {update.Version} متاح"),
                T("Swivurl closes for a moment while it updates. Your settings and rules are kept.", "سيُغلق Swivurl لحظات أثناء التحديث. تبقى إعداداتك وقواعدك."),
                "\uE896", actions);
        }
        else
        {
            string status = host.LastUpdateCheck is { } at
                ? T($"You have the latest version. Last checked {at.ToString("t", Strings.Culture)}.", $"لديك أحدث إصدار. آخر فحص {at.ToString("t", Strings.Culture)}.")
                : T("Not checked yet.", "لم يتم الفحص بعد.");
            Button? check = null;
            var ring = new ProgressRing { Width = 16, Height = 16, IsActive = false, Visibility = Visibility.Collapsed };
            check = Ui.Button(T("Check now", "افحص الآن"), async () =>
            {
                check!.IsEnabled = false;
                ring.IsActive = true;
                ring.Visibility = Visibility.Visible;
                try
                {
                    // A check often takes a fraction of a second; keep "Checking" up long enough to be seen.
                    var minimum = Task.Delay(700);
                    await host.CheckForUpdatesAsync(redraw: false);
                    await minimum;
                    RedrawUpdateStatus?.Invoke();
                }
                catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
                {
                    Log.Warn($"Update check failed: {ex.Message}");
                    w.Notify(T($"Could not check for updates: {ex.Message}", $"تعذر البحث عن تحديثات: {ex.Message}"), InfoBarSeverity.Error);
                    check.IsEnabled = true;
                    ring.IsActive = false;
                    ring.Visibility = Visibility.Collapsed;
                }
            });
            var actions = Ui.Row(ring, check);
            actions.Spacing = 10;
            return Ui.Card(T("Swivurl is up to date", "Swivurl محدَّث"), status, "\uE895", actions);
        }
    }

    private static void OpenFolder(string path)
    {
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = false })?.Dispose();
    }
}
