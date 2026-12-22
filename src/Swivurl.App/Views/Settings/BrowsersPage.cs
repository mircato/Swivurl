using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Swivurl.App.Services;
using Swivurl.Core.Launching;
using Swivurl.Core.Models;
using Swivurl.Core.Platform;
using static Swivurl.App.Services.Strings;

namespace Swivurl.App.Preferences;

internal static class BrowsersPage
{
    public static UIElement Build(SettingsWindow w)
    {
        var s = w.Settings;
        var page = Ui.Column(4);

        page.Children.Add(Ui.Text(T(
            "The picker lists these in this order; keys 1–9 follow it. Hidden browsers stay available to rules.",
            $"تظهر المتصفحات في نافذة الاختيار بهذا الترتيب، وتتبعه مفاتيح الأرقام {Ltr("1–9")}. المتصفحات المخفية تبقى متاحة للقواعد."), secondary: true));

        var actions = Ui.Row(
            Ui.Button(T("Add browser", "إضافة متصفح"), async () => await AddCustomAsync(w), "", accent: true),
            Ui.Button(T("Add profiles", "إضافة الملفات الشخصية"), () =>
            {
                int added = ProfileDetector.ForCurrentUser().AddProfileEntries(s.Browsers);
                if (added > 0) w.Save();
                w.Refresh();
                string newProfiles = Counted(added, "profile", "profiles",
                    Ar(added, "ملف شخصي واحد", "ملفين شخصيين", "ملفات شخصية", "ملفًا شخصيًا", "ملف شخصي"));
                w.Notify(added > 0
                    ? T($"Added {newProfiles}. Hide the ones you don't use.",
                        $"تمت إضافة {newProfiles}. أخفِ ما لا تستخدمه.")
                    : T("No new profiles found. Browsers with a single profile are not split.", "لا توجد ملفات شخصية جديدة. المتصفحات ذات الملف الواحد لا تُقسم."),
                    InfoBarSeverity.Informational);
            }, ""),
            Ui.Button(T("Scan again", "إعادة البحث"), () =>
            {
                bool changed = BrowserDetector.Merge(s.Browsers, BrowserDetector.Detect());
                if (changed) w.Save();
                w.Refresh();
                w.Notify(changed ? T("Browser list updated.", "تم تحديث قائمة المتصفحات.") : T("Nothing new found.", "لم يتم العثور على جديد."), InfoBarSeverity.Informational);
            }, ""));
        actions.Margin = new Thickness(0, 8, 0, 8);
        page.Children.Add(actions);

        if (s.Browsers.Count == 0)
            page.Children.Add(Ui.EmptyState(NoBrowsers));

        foreach (var browser in s.Browsers)
            page.Children.Add(BrowserCard(w, browser));

        return page;
    }

    private static UIElement BrowserCard(SettingsWindow w, BrowserEntry browser)
    {
        var s = w.Settings;
        var icon = new ImageIcon { Width = 24, Height = 24 };
        _ = LoadIconAsync(icon, browser.ExecutablePath);

        var description = Ui.Column(2);
        if (browser.Profile is not null)
            description.Children.Add(Ui.Text(T($"Profile: {browser.Profile}", $"الملف الشخصي: {browser.Profile}"), secondary: true, size: 12));
        description.Children.Add(Ui.Ltr(browser.ExecutablePath));
        if (!browser.IsInstalled)
            description.Children.Add(new TextBlock { Text = NotInstalled, FontSize = 12, Style = Ui.Style("SwCautionText") });

        int usedBy = s.Rules.Count(r => r.TargetBrowserId == browser.Id);
        // Detected browsers come back on the next scan, so they can only be hidden.
        bool canDelete = browser.IsCustom || browser.Profile is not null || !browser.IsInstalled;

        var visible = new ToggleSwitch
        {
            IsOn = !browser.Hidden,
            OnContent = T("Shown", "ظاهر"),
            OffContent = T("Hidden", "مخفي"),
            MinWidth = 0,
        };
        visible.Toggled += (_, _) =>
        {
            if (!visible.IsOn && !w.Settings.Browsers.Any(b => b != browser && b.IsInstalled && !b.Hidden))
            {
                // The picker needs at least one browser to offer.
                visible.IsOn = true;
                w.Notify(T("Keep at least one browser visible in the picker.", "أبقِ متصفحًا واحدًا على الأقل ظاهرًا في نافذة الاختيار."), InfoBarSeverity.Warning);
                return;
            }
            browser.Hidden = !visible.IsOn;
            w.Save();
        };

        var card = new CommunityToolkit.WinUI.Controls.SettingsCard
        {
            Header = browser.Name,
            Description = description,
            HeaderIcon = icon,
            Content = Ui.Row(visible, Ui.ListActions(s.Browsers, browser, () => { w.Save(); w.Refresh(); },
                edit: async () => await EditAsync(w, browser),
                delete: canDelete ? async () =>
                {
                    string warning = usedBy > 0
                        ? T($" {Rules(usedBy)} use it and will stop working.", $" تستخدمه {Rules(usedBy)} وستتوقف عن العمل.", count: usedBy)
                        : "";
                    if (!await w.ConfirmAsync(T($"Remove {browser.Name}?", $"إزالة {browser.Name}؟"),
                            T("It will no longer appear in Swivurl.", "لن يظهر في Swivurl بعد الآن.") + warning, Delete))
                        return;
                    s.Browsers.Remove(browser);
                    if (s.FallbackBrowserId == browser.Id) s.FallbackBrowserId = null;
                    w.Save();
                    w.Refresh();
                } : null)),
        };
        return card;
    }

    private static async Task LoadIconAsync(ImageIcon target, string exePath)
    {
        if (await IconCache.GetAsync(exePath) is { } source)
            target.Source = source;
    }

    private static async Task AddCustomAsync(SettingsWindow w)
    {
        string? path = await w.PickFileAsync(".exe");
        if (path is null)
            return;
        var entry = new BrowserEntry
        {
            Name = Path.GetFileNameWithoutExtension(path),
            ExecutablePath = path,
            IsCustom = true,
        };
        if (await EditAsync(w, entry, isNew: true))
            w.Notify(T($"Added {entry.Name}.", $"تمت إضافة {entry.Name}."));
    }

    /// <summary>Returns true when saved.</summary>
    private static async Task<bool> EditAsync(SettingsWindow w, BrowserEntry browser, bool isNew = false)
    {
        var name = Ui.TextBox(T("Name", "الاسم"), browser.Name);
        var path = Ui.TextBox(T("Program", "البرنامج"), browser.ExecutablePath, ltr: true);
        path.IsReadOnly = !browser.IsCustom;

        var profiles = ProfileDetector.ForCurrentUser().Detect(browser.ExecutablePath);
        var profile = new ComboBox { Header = T("Profile", "الملف الشخصي"), MinWidth = 260, IsEditable = true };
        profile.Items.Add(T("None", "بدون"));
        foreach (var p in profiles)
            profile.Items.Add(p.Directory == p.DisplayName ? p.Directory : $"{p.DisplayName} ({p.Directory})");
        int match = profiles.FindIndex(p => p.Directory == browser.Profile);
        if (browser.Profile is null) profile.SelectedIndex = 0;
        else if (match >= 0) profile.SelectedIndex = match + 1;
        else
        {
            // Not found on this PC (a deleted profile, an imported browser): listed too, because text set
            // before the box is on screen stays invisible until the box is clicked.
            profile.Items.Add(browser.Profile);
            profile.SelectedIndex = profile.Items.Count - 1;
        }

        var args = Ui.TextBox(T("Extra arguments", "معاملات إضافية"), browser.ExtraArguments, T("e.g. --new-window", $"مثل {Ltr("--new-window")}"), ltr: true);
        var privateArg = Ui.TextBox(T("Private window argument", "معامل النافذة الخاصة"), browser.PrivateArgument,
            BrowserKind.DefaultPrivateArgument(browser.ExecutablePath) ?? T("Needed for private windows, e.g. --incognito", $"مطلوب للنوافذ الخاصة، مثل {Ltr("--incognito")}"), ltr: true);

        var form = Ui.Column(12, name, path, profile, args, privateArg);
        form.MinWidth = 420;
        if (browser.IsCustom)
        {
            var browse = Ui.Button(Browse, async () =>
            {
                if (await w.PickFileAsync(".exe") is { } picked) path.Text = picked;
            });
            form.Children.Insert(2, browse);
        }

        var problem = Ui.ProgramProblemText();
        form.Children.Add(problem);
        var dialog = w.Dialog(isNew ? T("Add browser", "إضافة متصفح") : T($"Edit {browser.Name}", $"تعديل {browser.Name}"), form, Strings.Save);
        void Validate() => dialog.IsPrimaryButtonEnabled = name.Text.Trim().Length > 0 && path.Text.Trim().Length > 0
            && Ui.ShowProgramProblem(problem, path.Text);
        name.TextChanged += (_, _) => Validate();
        path.TextChanged += (_, _) => Validate();
        Validate();

        if (await w.ShowDialogAsync(dialog) != ContentDialogResult.Primary)
            return false;

        browser.Name = name.Text.Trim();
        if (browser.IsCustom)
        {
            browser.ExecutablePath = path.Text.Trim().Trim('"');
            browser.IsInstalled = File.Exists(browser.ExecutablePath);
        }
        browser.Profile = profile.SelectedIndex switch
        {
            0 => null,
            > 0 when profile.SelectedIndex <= profiles.Count => profiles[profile.SelectedIndex - 1].Directory,
            > 0 => browser.Profile, // the one that is not on this PC
            _ => TypedProfile(profile.Text, profiles),
        };
        browser.ExtraArguments = string.IsNullOrWhiteSpace(args.Text) ? null : args.Text.Trim();
        browser.PrivateArgument = string.IsNullOrWhiteSpace(privateArg.Text) ? null : privateArg.Text.Trim();

        if (isNew)
            w.Settings.Browsers.Add(browser);
        w.Save();
        w.Refresh();
        return true;
    }

    /// <summary>
    /// Text typed into the profile box. Editing a listed entry leaves its label ("Work (Profile 1)") in the
    /// box: that, or a profile's name, means that profile's folder, which is what the browser needs.
    /// </summary>
    private static string? TypedProfile(string? text, List<BrowserProfile> profiles)
    {
        string typed = text?.Trim() ?? "";
        if (typed.Length == 0 || typed == T("None", "بدون"))
            return null;
        foreach (var p in profiles)
        {
            string label = p.Directory == p.DisplayName ? p.Directory : $"{p.DisplayName} ({p.Directory})";
            if (typed.Equals(label, StringComparison.CurrentCultureIgnoreCase) ||
                typed.Equals(p.Directory, StringComparison.OrdinalIgnoreCase) ||
                typed.Equals(p.DisplayName, StringComparison.CurrentCultureIgnoreCase))
                return p.Directory;
        }
        return typed;
    }
}
