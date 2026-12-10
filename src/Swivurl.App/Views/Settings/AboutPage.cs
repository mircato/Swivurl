using System.Diagnostics;
using System.Reflection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Swivurl.App.Services;
using Swivurl.Core.Diagnostics;
using Swivurl.Core.Platform;
using Swivurl.Core.Storage;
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

    private static void OpenFolder(string path)
    {
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = false })?.Dispose();
    }
}
