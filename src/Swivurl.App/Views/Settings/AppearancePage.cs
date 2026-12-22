using Microsoft.UI.Xaml;
using Swivurl.Core.Localization;
using Swivurl.Core.Models;
using static Swivurl.App.Services.Strings;

namespace Swivurl.App.Preferences;

internal static class AppearancePage
{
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
            // Each language by its own name, so it can be found from any other one.
            Ui.Combo([T("Use Windows language", "حسب لغة Windows"), .. UiLanguages.All.Select(l => l.NativeName)],
                Array.FindIndex(UiLanguages.All, l => l.Code == a.Language) + 1, i =>
            {
                a.Language = i == 0 ? "system" : UiLanguages.All[i - 1].Code;
                w.Save();
                // Rebuild after the combo box has finished its own selection handling.
                w.DispatcherQueue.TryEnqueue(() => w.Host.ApplyLanguage());
            })));

        return page;
    }
}
