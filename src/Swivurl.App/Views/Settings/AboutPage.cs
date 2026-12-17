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
            Ui.Button(T("Open folder", "فتح المجلد"), () => OpenFolder(w, AppPaths.RoamingDir))));
        page.Children.Add(Ui.Card(T("Logs", "السجلات التقنية"), T("Attach these when reporting a problem.", "أرفقها عند الإبلاغ عن مشكلة."), "",
            Ui.Button(T("Open folder", "فتح المجلد"), () => OpenFolder(w, AppPaths.LogDir))));

        page.Children.Add(Ui.Section(T("Uninstall", "إلغاء التثبيت")));
        page.Children.Add(Ui.Card(
            T("Uninstall Swivurl", "إلغاء تثبيت Swivurl"),
            T("Removes the program, its shortcuts and its registration as a browser. Your settings are kept, in case you reinstall.",
              "يحذف البرنامج واختصاراته وتسجيله كمتصفح. تبقى إعداداتك في حال أعدت التثبيت."),
            "\uE74D", // Delete
            Ui.Button(T("Uninstall", "إلغاء التثبيت"), () =>
            {
                // The launcher does the real uninstall (the same one as Windows Settings → Installed apps),
                // asks first, and closes this app before removing the files.
                if (!File.Exists(AppHost.LauncherPath))
                {
                    w.Notify(Strings.LauncherMissing, InfoBarSeverity.Error);
                    return;
                }
                try
                {
                    var psi = new ProcessStartInfo(AppHost.LauncherPath) { UseShellExecute = false };
                    psi.ArgumentList.Add("--uninstall");
                    Process.Start(psi)?.Dispose();
                }
                catch (System.ComponentModel.Win32Exception ex)
                {
                    Log.Error("Could not start the uninstaller", ex);
                    w.Notify(T("The uninstaller could not be started.", "تعذّر تشغيل أداة إلغاء التثبيت."), InfoBarSeverity.Error);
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
                    w.Notify(T($"The update could not be installed: {Reason(ex)}", $"تعذر تثبيت التحديث: {Reason(ex)}"), InfoBarSeverity.Error);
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
            DateTime? at = host.LastUpdateCheck ?? AppHost.LastUpToDateCheck()?.ToLocalTime();
            string when = at is not { } t ? "" : t.Date == DateTime.Today ? t.ToString("t", Strings.Culture) : t.ToString("d MMM, t", Strings.Culture);
            string status = at is not null
                ? T($"You have the latest version. Last checked {when}.", $"لديك أحدث إصدار. آخر فحص {when}.")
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
                    w.Notify(T($"Could not check for updates: {Reason(ex)}", $"تعذر البحث عن تحديثات: {Reason(ex)}"), InfoBarSeverity.Error);
                    check.IsEnabled = true;
                    ring.IsActive = false;
                    ring.Visibility = Visibility.Collapsed;
                }
            });
            var actions = Ui.Row(ring, check);
            actions.Spacing = 10;
            return Ui.Card(at is not null ? T("Swivurl is up to date", "Swivurl محدَّث") : T("Updates", "التحديثات"), status, "\uE895", actions);
        }
    }

    private static void OpenFolder(SettingsWindow w, string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            var psi = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
            psi.ArgumentList.Add(path);
            Process.Start(psi)?.Dispose();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Log.Warn($"Could not open a folder: {ex.Message}");
            w.Notify(T($"The folder could not be opened: {path}", $"تعذّر فتح المجلد: {path}"), InfoBarSeverity.Error);
        }
    }
}
