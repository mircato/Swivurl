using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Swivurl.App.Services;
using Swivurl.Core.Diagnostics;
using Swivurl.Core.Migration;
using Swivurl.Core.Platform;
using Swivurl.Core.Storage;
using static Swivurl.App.Services.Strings;

namespace Swivurl.App.Preferences;

internal static class GeneralPage
{
    public static UIElement Build(SettingsWindow w)
    {
        var s = w.Settings;
        var page = Ui.Column(4);

        // ---- Default browser ----
        bool isDefault = DefaultBrowserCheck.IsSwivurlDefault();
        page.Children.Add(Ui.Card(
            T("Default browser", "المتصفح الافتراضي"),
            isDefault
                ? T("Swivurl is your default browser. Links from other apps come here first.", "Swivurl هو متصفحك الافتراضي. الروابط من التطبيقات الأخرى تمر عليه أولًا.")
                : T("Swivurl is not your default browser yet, so links skip it.", "Swivurl ليس متصفحك الافتراضي بعد، لذلك لا تمر عليه الروابط."),
            isDefault ? "" : "",
            Ui.Button(isDefault ? T("Default apps", "التطبيقات الافتراضية") : SetDefault, () =>
            {
                if (AppHost.MakeDefault() is { } error) w.Notify(error, InfoBarSeverity.Error);
                else w.Notify(SetDefaultNext, InfoBarSeverity.Informational);
            }, accent: !isDefault)));

        // ---- Behaviour ----
        page.Children.Add(Ui.Section(T("Behavior", "السلوك")));

        page.Children.Add(Ui.Card(
            T("Start with Windows", "التشغيل مع Windows"),
            T("Starts quietly in the notification area so the first link opens instantly.", "يبدأ بهدوء في منطقة الإشعارات، فيُفتح أول رابط فورًا."),
            "",
            Ui.Toggle(s.General.LaunchAtStartup, on =>
            {
                s.General.LaunchAtStartup = on;
                // Starting with Windows only helps if Swivurl then stays in the notification area.
                bool trayToo = on && !s.General.KeepRunningInTray;
                if (trayToo)
                {
                    s.General.KeepRunningInTray = true;
                    w.Host.SetTrayEnabled(true);
                }
                w.Save();
                if (AppHost.SetLaunchAtStartup(on) is { } error) w.Notify(error, InfoBarSeverity.Error);
                if (trayToo) w.DispatcherQueue.TryEnqueue(w.Refresh);
            })));

        page.Children.Add(Ui.Card(
            T("Keep running in the notification area", "البقاء في منطقة الإشعارات"),
            T("The picker appears instantly. When off, Swivurl closes after each link.", "تظهر نافذة الاختيار فورًا. عند الإيقاف يُغلق Swivurl بعد كل رابط."),
            "",
            Ui.Toggle(s.General.KeepRunningInTray, on =>
            {
                s.General.KeepRunningInTray = on;
                // Without the tray, a copy started with Windows would only sit there invisibly.
                bool startupToo = !on && s.General.LaunchAtStartup;
                if (startupToo)
                {
                    s.General.LaunchAtStartup = false;
                    if (AppHost.SetLaunchAtStartup(false) is { } error) w.Notify(error, InfoBarSeverity.Error);
                }
                w.Save();
                w.Host.SetTrayEnabled(on);
                if (startupToo) w.DispatcherQueue.TryEnqueue(w.Refresh);
            })));

        page.Children.Add(Ui.Card(
            T("Open matching links directly", "فتح الروابط المطابقة مباشرة"),
            T("When a rule matches, open its browser without asking. When off, the rule's browser is only suggested.", "عند تطابق قاعدة يُفتح متصفحها دون سؤال. عند الإيقاف يُقترح متصفحها فقط."),
            "",
            Ui.Toggle(s.General.OpenDirectlyOnRuleMatch, on => { s.General.OpenDirectlyOnRuleMatch = on; w.Save(); })));

        var browsers = s.Browsers.Where(b => b.IsInstalled).ToList();
        var labels = new List<string> { T("First browser in the list", "أول متصفح في القائمة") };
        labels.AddRange(browsers.Select(b => b.Name));
        int selected = browsers.FindIndex(b => b.Id == s.FallbackBrowserId) + 1;
        page.Children.Add(Ui.Card(
            T("Fallback browser", "المتصفح الاحتياطي"),
            T("Used if the picker cannot be shown.", "يُستخدم إذا تعذر عرض نافذة الاختيار."),
            "",
            Ui.Combo([.. labels], selected, i => { s.FallbackBrowserId = i == 0 ? null : browsers[i - 1].Id; w.Save(); })));

        // ---- Weekend ----
        string WeekendSummary() => string.Join(T(", ", "، "), MondayFirst().Where(d => s.General.WeekendDays?.Contains(d) == true).Select(DayName));
        var summary = Ui.Text(WeekendSummary(), secondary: true);
        var weekend = Ui.Expander(
            T("Weekend", "عطلة نهاية الأسبوع"),
            T("Used by rules that apply on workdays or weekends.", "تستخدمها القواعد الخاصة بأيام العمل أو عطلة نهاية الأسبوع."),
            "",
            summary);
        // Wraps onto a second line when the window is narrow or the day names are long.
        var days = new WrapPanel { HorizontalSpacing = 16, VerticalSpacing = 4, UniformWidth = true };
        foreach (var day in OrderedWeek())
        {
            var box = new CheckBox { Content = DayName(day), IsChecked = s.General.WeekendDays?.Contains(day) == true, MinWidth = 0 };
            box.Click += (_, _) =>
            {
                var list = s.General.WeekendDays ??= [];
                list.Remove(day);
                if (box.IsChecked == true) list.Add(day);
                list.Sort();
                w.Save();
                summary.Text = WeekendSummary();
            };
            days.Children.Add(box);
        }
        weekend.Items.Add(new CommunityToolkit.WinUI.Controls.SettingsCard { Content = days, HorizontalContentAlignment = HorizontalAlignment.Left, ContentAlignment = CommunityToolkit.WinUI.Controls.ContentAlignment.Left });
        page.Children.Add(weekend);

        // ---- Backup ----
        page.Children.Add(Ui.Section(T("Backup and transfer", "النسخ الاحتياطي والنقل")));

        page.Children.Add(Ui.Card(
            T("Export settings", "تصدير الإعدادات"),
            T("Browsers, rules and options in one file. History is not included.", "المتصفحات والقواعد والخيارات في ملف واحد. السجل غير مشمول."),
            "",
            Ui.Button(T("Export…", "تصدير…"), async () => await ExportAsync(w))));

        page.Children.Add(Ui.Card(
            T("Import settings", "استيراد الإعدادات"),
            T("Replaces your current browsers, rules and options with the ones in the file.", "يستبدل المتصفحات والقواعد والخيارات الحالية بما في الملف."),
            "",
            Ui.Button(T("Import…", "استيراد…"), async () => await ImportAsync(w))));

        if (LegacyImporter.IsAvailable)
        {
            page.Children.Add(Ui.Card(
                T("Import from BrowserPicker", "الاستيراد من BrowserPicker"),
                T("Brings over browsers, rules, cleaning options and history from the old app. Rules are added after yours.", "ينقل المتصفحات والقواعد وخيارات التنظيف والسجل من التطبيق القديم. تُضاف القواعد بعد قواعدك."),
                "",
                Ui.Button(T("Import", "استيراد"), async () => await ImportLegacyAsync(w))));
        }

        return page;
    }

    /// <summary>The week as the user's region writes it (Saturday first in Egypt, Monday first in Europe).</summary>
    private static IEnumerable<DayOfWeek> OrderedWeek()
    {
        var first = System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
        return Enumerable.Range(0, 7).Select(i => (DayOfWeek)(((int)first + i) % 7));
    }

    /// <summary>For the summary: "Friday, Saturday" and "Saturday, Sunday" both read naturally this way.</summary>
    private static IEnumerable<DayOfWeek> MondayFirst() => Enumerable.Range(1, 7).Select(i => (DayOfWeek)(i % 7));

    private static async Task ExportAsync(SettingsWindow w)
    {
        string? path = await w.PickSaveFileAsync($"swivurl-settings-{DateTime.Now:yyyy-MM-dd}", T("Swivurl settings", "إعدادات Swivurl"), ".json");
        if (path is null)
            return;
        try
        {
            await File.WriteAllTextAsync(path, SettingsStore.Serialize(w.Settings));
            w.Notify(T($"Exported to {Path.GetFileName(path)}.", $"تم التصدير إلى {Path.GetFileName(path)}."));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            w.Notify(Reason(ex), InfoBarSeverity.Error);
        }
    }

    private static async Task ImportAsync(SettingsWindow w)
    {
        string? path = await w.PickFileAsync(".json");
        if (path is null)
            return;

        Core.Models.Settings imported;
        try
        {
            imported = SettingsStore.ParseExported(await File.ReadAllTextAsync(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            w.Notify(T($"This file can't be imported: {Reason(ex)}", $"لا يمكن استيراد هذا الملف: {Reason(ex)}"), InfoBarSeverity.Error);
            return;
        }

        if (!await w.ConfirmAsync(
                T("Replace your settings?", "استبدال إعداداتك؟"),
                T($"{Browsers(imported.Browsers.Count)} and {Rules(imported.Rules.Count)} will replace what you have now.",
                  $"سيحل {Browsers(imported.Browsers.Count)} و{Rules(imported.Rules.Count)} محل ما لديك الآن."),
                T("Replace", "استبدال")))
            return;

        // Browsers from another PC may live elsewhere; keep this PC's detected ones too.
        BrowserDetector.Merge(imported.Browsers, BrowserDetector.Detect());
        var target = w.Settings;
        target.Browsers = imported.Browsers;
        target.Rules = imported.Rules;
        target.RewriteRules = imported.RewriteRules;
        target.FileRules = imported.FileRules;
        target.FallbackBrowserId = imported.FallbackBrowserId;
        target.Cleaner = imported.Cleaner;
        target.History = imported.History;
        target.Appearance = imported.Appearance;
        target.General = imported.General;
        w.Save();
        Log.Info($"Imported settings from {path}");
        w.Host.ApplyWholeSettings();
        w.Notify(T("Settings imported.", "تم استيراد الإعدادات."));
    }

    private static string SkippedText(SkippedItem item)
    {
        string name = item.Name ?? "";
        return item.Reason switch
        {
            SkipReason.BrowserNotFound => T($"rule \"{name}\" (its browser is not here)", $"القاعدة \"{name}\" (متصفحها غير موجود)"),
            SkipReason.BrowserUnsupported => T($"{name} (no longer supported)", $"{name} (لم يعد مدعومًا)"),
            SkipReason.RewriteMatchesEverything => T($"rewrite rule \"{name}\" (it would change every link)", $"قاعدة إعادة الكتابة \"{name}\" (كانت ستغيّر كل رابط)"),
            SkipReason.Scripting => T("scripts (not part of this version)", "السكربتات (ليست في هذا الإصدار)"),
            _ => T("cloud sync (not part of this version)", "المزامنة السحابية (ليست في هذا الإصدار)"),
        };
    }

    private static async Task ImportLegacyAsync(SettingsWindow w)
    {
        if (!await w.ConfirmAsync(
                T("Import from BrowserPicker?", "الاستيراد من BrowserPicker؟"),
                T("Your current settings stay. Browsers already here are matched, not duplicated. AI keys, security feeds, sync and scripts are not imported.",
                  "تبقى إعداداتك الحالية. المتصفحات الموجودة تُطابق ولا تتكرر. لا تُستورد مفاتيح الذكاء الاصطناعي ولا مصادر الحماية ولا المزامنة ولا السكربتات."),
                T("Import", "استيراد")))
            return;

        try
        {
            var report = LegacyImporter.Import(await File.ReadAllTextAsync(LegacyImporter.DefaultPath), w.Settings, out var history);
            var store = w.Host.History;
            int max = w.Settings.History.MaxEntries;
            // Off the UI thread, in one write, and only links not imported before.
            report.HistoryImported = await Task.Run(() => store.AppendNew(history, max));
            w.Save();
            Log.Info($"Imported BrowserPicker config: {report.BrowsersAdded} added, {report.BrowsersMatched} matched, {report.RulesImported} rules, {report.HistoryImported} history");

            w.Host.ApplyWholeSettings();
            int linkRules = report.RewriteRulesImported + report.FileRulesImported;
            string linkRuleCount = Counted(linkRules, "link rule", "link rules", $"{Rules(linkRules, genitive: true)} للروابط");
            string historyCount = Counted(report.HistoryImported, "history entry", "history entries",
                Ar(report.HistoryImported, "عنصر واحد", "عنصرين", "عناصر", "عنصرًا", "عنصر"));
            string summary = T(
                $"Imported {Browsers(report.BrowsersAdded + report.BrowsersMatched)}, {Rules(report.RulesImported)}, {linkRuleCount} and {historyCount}.",
                $"تم استيراد {Browsers(report.BrowsersAdded + report.BrowsersMatched, genitive: true)} و{Rules(report.RulesImported, genitive: true)} و{linkRuleCount} " +
                $"و{historyCount} من السجل.");
            if (report.Skipped.Count > 0)
                summary += " " + T("Not imported: ", "لم يُستورد: ") + string.Join(T("; ", "؛ "), report.Skipped.Select(SkippedText));
            w.Notify(summary);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException)
        {
            Log.Error("BrowserPicker import failed", ex);
            w.Notify(Reason(ex), InfoBarSeverity.Error);
        }
    }
}
