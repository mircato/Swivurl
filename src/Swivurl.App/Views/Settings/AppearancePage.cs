using Microsoft.UI.Xaml;
using Swivurl.Core.Models;
using static Swivurl.App.Services.Strings;

namespace Swivurl.App.Preferences;

internal static class AppearancePage
{
    private static readonly string[] Languages = ["system", "en", "ar"];

    public static UIElement Build(SettingsWindow w)
    {
        var a = w.Settings.Appearance;
        var page = Ui.Column(4);

        page.Children.Add(Ui.Card(T("Theme", "السمة"), null, "",
            Ui.Combo([T("Use Windows setting", "حسب إعداد Windows"), T("Light", "فاتح"), T("Dark", "داكن")], (int)a.Theme, i =>
            {
                a.Theme = (ThemeMode)i;
                w.Save();
                w.ApplyAppearance();
            })));

        page.Children.Add(Ui.Card(T("Window material", "خامة النافذة"), T("Mica lets the desktop color show through.", "تسمح Mica بظهور لون سطح المكتب من خلال النافذة."), "",
            Ui.Combo(["Mica", "Mica Alt", "Acrylic", T("Solid", "خلفية ثابتة")], (int)a.Backdrop, i =>
            {
                a.Backdrop = (BackdropKind)i;
                w.Save();
                w.ApplyAppearance();
            })));

        page.Children.Add(Ui.Card(T("Language", "اللغة"), null, "",
            Ui.Combo([T("Use Windows language", "حسب لغة Windows"), "English", "العربية"], Math.Max(0, Array.IndexOf(Languages, a.Language)), i =>
            {
                a.Language = Languages[i];
                w.Save();
                // Rebuild after the combo box has finished its own selection handling.
                w.DispatcherQueue.TryEnqueue(() => w.Host.ApplyLanguage());
            })));

        return page;
    }
}
