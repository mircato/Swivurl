using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Swivurl.App.Services;
using Swivurl.Core.Models;
using Swivurl.Core.Platform;
using Swivurl.Core.Routing;
using static Swivurl.App.Services.Strings;

namespace Swivurl.App.Preferences;

internal static class RulesPage
{
    public static UIElement Build(SettingsWindow w)
    {
        var s = w.Settings;
        var page = Ui.Column(4);

        page.Children.Add(Ui.Text(T(
            "Checked from top to bottom; the first rule that matches decides. Every condition you set must match.",
            "تُفحص من الأعلى للأسفل، وأول قاعدة تتطابق هي التي تقرر. يجب أن تتحقق كل الشروط التي تحددها."), secondary: true));

        page.Children.Add(Tester(w));

        var add = Ui.Button(T("Add rule", "إضافة قاعدة"), async () =>
        {
            var rule = new Rule { TargetBrowserId = s.Browsers.FirstOrDefault(b => b.IsInstalled && !b.Hidden)?.Id ?? "" };
            if (await EditAsync(w, rule))
            {
                s.Rules.Add(rule);
                w.Save();
                w.Refresh();
            }
        }, "", accent: true);
        add.Margin = new Thickness(0, 16, 0, 8);
        page.Children.Add(add);

        if (s.Rules.Count == 0)
            page.Children.Add(Ui.EmptyState(T(
                "No rules yet. Add one here, or tick \"Always open … in the chosen browser\" in the picker.",
                "لا توجد قواعد بعد. أضف واحدة هنا، أو فعّل \"افتح … دائمًا في المتصفح الذي تختاره\" في نافذة الاختيار.")));

        foreach (var rule in s.Rules)
            page.Children.Add(RuleCard(w, rule));

        return page;
    }

    private static UIElement RuleCard(SettingsWindow w, Rule rule)
    {
        var s = w.Settings;
        var browser = s.Browsers.FirstOrDefault(b => b.Id == rule.TargetBrowserId);
        string target = browser is null ? T("missing browser", "متصفح غير موجود") : browser.Name;
        if (rule.OpenPrivate) target += T(" (private)", " (نافذة خاصة)");

        var description = Ui.Column(2);
        bool named = !string.IsNullOrWhiteSpace(rule.Name);
        if (named || rule.UrlPattern is null)
            description.Children.Add(Ui.Ltr(rule.UrlPattern ?? T("Any link", "أي رابط"), secondary: true));
        description.Children.Add(Ui.Text($"{Arrow} {target}{Conditions(rule, s)}", secondary: true, size: 12));

        var enabled = Ui.Toggle(rule.Enabled, on => { rule.Enabled = on; w.Save(); });
        return new CommunityToolkit.WinUI.Controls.SettingsCard
        {
            Header = named ? rule.Name : rule.UrlPattern ?? T("Every link", "كل الروابط"),
            Description = description,
            Content = Ui.Row(enabled, Ui.ListActions(s.Rules, rule, () => { w.Save(); w.Refresh(); },
                edit: async () =>
                {
                    if (await EditAsync(w, rule)) { w.Save(); w.Refresh(); }
                },
                delete: async () =>
                {
                    if (!await w.ConfirmAsync(T("Delete this rule?", "حذف هذه القاعدة؟"), rule.Name.Length > 0 ? rule.Name : rule.UrlPattern ?? "", Delete))
                        return;
                    s.Rules.Remove(rule);
                    w.Save();
                    w.Refresh();
                })),
        };
    }

    /// <summary>
    /// One step of the tester's explanation in the user's language. A link or path goes on its own
    /// left-to-right line: inside an Arabic sentence its parts would be reordered.
    /// </summary>
    private static UIElement StepText(RouteStep step)
    {
        string name = step.Name is { Length: > 0 } n ? n : T("(no name)", "(بلا اسم)");
        string text = step.Kind switch
        {
            RouteStepKind.NoLink => T("No link given.", "لم يُكتب رابط."),
            RouteStepKind.LocalPage => T("A page on this PC; the picker asks.", "صفحة على هذا الجهاز. ستظهر نافذة الاختيار."),
            RouteStepKind.Rewritten => T($"Changed by \"{name}\":", $"غيّرته القاعدة \"{name}\":"),
            RouteStepKind.Unwrapped => T($"Redirect by {name} skipped; the real link:", $"تم تخطي تحويل {name}؛ الرابط الحقيقي:"),
            RouteStepKind.ScannerKept => T($"Checked by {name}: it opens through the check, rules look at:",
                                           $"يُفتح الرابط عبر {name} لفحصه، وتُطبَّق القواعد على العنوان:"),
            RouteStepKind.NotWeb => T("Not a web link; the picker asks.", "ليس رابط ويب. ستظهر نافذة الاختيار."),
            RouteStepKind.TrackingRemoved => T("Tracking removed:", "أُزيل التتبع:"),
            RouteStepKind.FileRule => T($"File rule \"{name}\" opens it with:", $"قاعدة الملفات \"{name}\" تفتحه باستخدام:"),
            RouteStepKind.RuleBrowserMissing => T($"Rule \"{name}\" matches, but its browser is missing; checking the next rule.",
                                                  $"القاعدة \"{name}\" تنطبق لكن متصفحها غير موجود؛ يُنظر في القاعدة التالية."),
            RouteStepKind.RuleOpens => step.Private
                ? T($"Rule \"{name}\" opens {step.Detail} (private).", $"القاعدة \"{name}\" تفتح {step.Detail} (نافذة خاصة).")
                : T($"Rule \"{name}\" opens {step.Detail}.", $"القاعدة \"{name}\" تفتح {step.Detail}."),
            RouteStepKind.RuleSuggests => T($"Rule \"{name}\" suggests {step.Detail}; the picker asks.",
                                            $"القاعدة \"{name}\" تقترح {step.Detail}. ستظهر نافذة الاختيار."),
            _ => T("No rule matches; the picker asks.", "لا تنطبق أي قاعدة. ستظهر نافذة الاختيار."),
        };
        var line = Ui.Text("• " + text, secondary: true, size: 12);
        line.TextWrapping = TextWrapping.Wrap;
        if (step.Kind is not (RouteStepKind.Rewritten or RouteStepKind.TrackingRemoved or RouteStepKind.FileRule
                or RouteStepKind.Unwrapped or RouteStepKind.ScannerKept) || step.Detail is null)
            return line;
        var detail = Ui.Ltr(step.Detail);
        detail.TextWrapping = TextWrapping.Wrap;
        detail.Margin = new Thickness(12, 0, 12, 0);
        return Ui.Column(0, line, detail);
    }

    private static string Conditions(Rule rule, Core.Models.Settings s)
    {
        var parts = new List<string>();
        if (rule.SourceApps.Count > 0)
            parts.Add(T("from ", "من ") + string.Join(", ", rule.SourceApps.Select(SourceAppDetector.FriendlyName)));
        if (rule.Days == DayFilter.Workdays) parts.Add(T("workdays", "أيام العمل"));
        if (rule.Days == DayFilter.Weekends) parts.Add(T("weekends", "عطلة نهاية الأسبوع"));
        // One-sided windows too ("from 18:00"), so the card never hides a condition the rule has.
        if (rule.StartTime is not null || rule.EndTime is not null)
            parts.Add($"‎{rule.StartTime ?? "00:00"}–{rule.EndTime ?? "24:00"}‎");
        return parts.Count == 0 ? "" : "  ·  " + string.Join("  ·  ", parts);
    }

    // ---------------- tester ----------------

    private static UIElement Tester(SettingsWindow w)
    {
        var url = new TextBox { PlaceholderText = "https://github.com/…", FlowDirection = FlowDirection.LeftToRight };
        var app = AppPicker.Single(w, T("From app (optional)", "من تطبيق (اختياري)"));
        var result = Ui.Column(4);

        int runs = 0;
        async void Run()
        {
            int run = ++runs;
            result.Children.Clear();
            if (string.IsNullOrWhiteSpace(url.Text))
                return;
            var settings = w.Settings;
            string? source = string.IsNullOrWhiteSpace(app.Text) ? null : RuleConditions.AppName(app.Text);
            string link = url.Text.Trim();

            // The same steps as a real click: a short link is expanded first, so rules see the real site.
            string? expandedFrom = null;
            if (settings.General.ExpandShortLinks && ShortLinkExpander.IsShortLink(link))
            {
                result.Children.Add(new TextBlock { Text = T("Expanding the short link…", "جارٍ فك الرابط المختصر…"), Style = Ui.Style("SwSecondaryText") });
                using var expander = new ShortLinkExpander();
                string expanded = await expander.ExpandAsync(link, TimeSpan.FromSeconds(2));
                if (run != runs)
                    return; // a newer test started meanwhile
                result.Children.Clear();
                if (expanded != link)
                {
                    expandedFrom = link;
                    link = expanded;
                }
            }

            var plan = RoutePlanner.Plan(link, RouteContext.Create(source, settings.General.WeekendDays), settings);

            string outcome = plan.Action switch
            {
                RouteAction.OpenInBrowser => T($"Opens in {plan.Browser!.Name}", $"يُفتح في {plan.Browser!.Name}") + (plan.OpenPrivate ? T(" (private)", " (نافذة خاصة)") : ""),
                RouteAction.OpenWithApp => T($"Opens with {Path.GetFileName(plan.FileRule!.AppPath)}", $"يُفتح باستخدام {Path.GetFileName(plan.FileRule!.AppPath)}"),
                RouteAction.OpenExternal => T("Handed to Windows (app link)", "يُسلَّم إلى Windows (رابط تطبيق)"),
                _ when plan.Browser is not null => T($"Shows the picker with {plan.Browser.Name} suggested", $"تظهر نافذة الاختيار مع اقتراح {plan.Browser.Name}"),
                _ => T("Shows the picker", "تظهر نافذة الاختيار"),
            };
            if (plan.Rule is not null)
                outcome += T($" — rule \"{RuleTitle(plan.Rule)}\"", $" — القاعدة \"{RuleTitle(plan.Rule)}\"");
            result.Children.Add(new TextBlock { Text = outcome, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            if (expandedFrom is not null)
                result.Children.Add(Ui.Ltr("• " + T("Short link expanded: ", "تم فك الرابط المختصر: ") + link));
            if (plan.Url != url.Text.Trim())
                result.Children.Add(Ui.Ltr(plan.Url));
            foreach (var step in plan.Trace ?? [])
                result.Children.Add(StepText(step));
        }

        url.KeyDown += (_, e) => { if (e.Key == Windows.System.VirtualKey.Enter) Run(); };
        app.QuerySubmitted += (_, _) => Run(); // after AppPicker has put the chosen name in the box

        var expander = Ui.Expander(
            T("Test a link", "اختبار رابط"),
            T("See what Swivurl would do with a link, and which rule decides.", "اعرف ماذا سيفعل Swivurl برابط، وأي قاعدة تقرر."),
            "");
        // A grid, not a row: the link box takes the room that is left, so the button is never cut off.
        var inputs = new Grid { ColumnSpacing = 8, HorizontalAlignment = HorizontalAlignment.Stretch };
        inputs.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        inputs.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        inputs.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var test = Ui.Button(T("Test", "اختبار"), Run, accent: true);
        test.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(app, 1);
        Grid.SetColumn(test, 2);
        inputs.Children.Add(url);
        inputs.Children.Add(app);
        inputs.Children.Add(test);
        if (Environment.GetEnvironmentVariable("SWIVURL_CAPTURE_SETTINGS") is { Length: > 0 })
            expander.IsExpanded = true; // so the captured page shows the tester
        // A card sizes its content to fit, so the star column alone would collapse. The row takes the
        // expander's width instead, less the card's indent under the header and its right padding.
        // (Items of a SettingsExpander must be cards: a bare panel there crashes XAML.)
        var body = Ui.Column(10, inputs, result);
        expander.SizeChanged += (_, e) => body.Width = Math.Max(300, e.NewSize.Width - 73 - 62);
        expander.Items.Add(new CommunityToolkit.WinUI.Controls.SettingsCard
        {
            Content = body,
            ContentAlignment = CommunityToolkit.WinUI.Controls.ContentAlignment.Left,
        });
        return expander;
    }

    private static string RuleTitle(Rule rule) => rule.Name.Length > 0 ? rule.Name : rule.UrlPattern ?? "*";

    // ---------------- editor ----------------

    /// <summary>Edits <paramref name="rule"/> in place. Returns true when saved.</summary>
    public static async Task<bool> EditAsync(SettingsWindow w, Rule rule)
    {
        var s = w.Settings;
        var name = Ui.TextBox(T("Name", "الاسم"), rule.Name, Optional);
        var pattern = Ui.TextBox(T("Link", "الرابط"), rule.UrlPattern, "github.com", ltr: true);
        var kind = new ComboBox { Header = T("Match as", "طريقة المطابقة"), MinWidth = 260 };
        kind.Items.Add(T("Site or address (github.com, github.com/org)", "موقع أو عنوان (github.com، github.com/org)"));
        kind.Items.Add(T("Wildcard (*.example.com/*)", $"نمط بعلامة * ({Ltr("*.example.com/*")})"));
        kind.Items.Add(T("Regular expression", "تعبير نمطي (Regex)"));
        kind.SelectedIndex = (int)rule.PatternKind;
        var patternError = new TextBlock { FontSize = 12, Style = Ui.Style("SwCriticalText"), TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };

        Action? validate = null; // set once the dialog exists
        var apps = AppPicker.Multi(w, T("From apps", "من التطبيقات"), rule.SourceApps, out var chosenApps, () => validate?.Invoke());

        var days = new ComboBox { Header = T("Days", "الأيام"), MinWidth = 200 };
        days.Items.Add(T("Any day", "أي يوم"));
        days.Items.Add(T("Workdays", "أيام العمل"));
        days.Items.Add(T("Weekend", "عطلة نهاية الأسبوع"));
        days.SelectedIndex = (int)rule.Days;

        // A rule may have only a start ("from 18:00") or only an end, written by hand or imported. The editor
        // shows both; unless the user touches them, the rule keeps exactly what it had.
        var oldStart = ParseTime(rule.StartTime);
        var oldEnd = ParseTime(rule.EndTime);
        bool hasTime = oldStart is not null || oldEnd is not null;
        bool timeTouched = false;
        var timeCheck = new CheckBox { Content = T("Only between", "فقط بين"), IsChecked = hasTime };
        var start = new TimePicker { ClockIdentifier = "24HourClock", SelectedTime = oldStart ?? new TimeSpan(0, 0, 0), IsEnabled = hasTime };
        var end = new TimePicker { ClockIdentifier = "24HourClock", SelectedTime = oldEnd ?? (oldStart is null ? new TimeSpan(17, 0, 0) : new TimeSpan(0, 0, 0)), IsEnabled = hasTime };
        if (!hasTime)
            start.SelectedTime = new TimeSpan(9, 0, 0);
        timeCheck.Click += (_, _) => { timeTouched = true; start.IsEnabled = end.IsEnabled = timeCheck.IsChecked == true; };
        start.SelectedTimeChanged += (_, _) => timeTouched = true;
        end.SelectedTimeChanged += (_, _) => timeTouched = true;
        var time = Ui.Column(6, timeCheck, Ui.Row(start, new TextBlock { Text = "–", VerticalAlignment = VerticalAlignment.Center }, end));

        var browsers = s.Browsers.ToList();
        var browser = new ComboBox { Header = T("Open in", "الفتح في"), MinWidth = 260 };
        foreach (var b in browsers)
            browser.Items.Add(b.Hidden ? $"{b.Name} ({Strings.Hidden})" : b.IsInstalled ? b.Name : $"{b.Name} ({NotInstalled})");
        browser.SelectedIndex = browsers.FindIndex(b => b.Id == rule.TargetBrowserId);
        var openPrivate = new CheckBox { Content = PrivateWindow, IsChecked = rule.OpenPrivate };

        var form = Ui.Column(12,
            name, pattern, kind, patternError, apps, days, time,
            Ui.Column(6, browser, openPrivate));
        form.MinWidth = 440;

        var catchAll = new TextBlock
        {
            Text = T("With no link and no apps, this rule catches every link and the rules below it never run.",
                     "بدون رابط وبدون تطبيقات، ستنطبق هذه القاعدة على كل الروابط ولن تعمل القواعد التي تليها."),
            FontSize = 12, TextWrapping = TextWrapping.Wrap, Style = Ui.Style("SwCautionText"), Visibility = Visibility.Collapsed,
        };
        form.Children.Insert(form.Children.IndexOf(patternError) + 1, catchAll);

        var dialog = w.Dialog(T("Rule", "قاعدة"), form, Strings.Save);
        void Validate()
        {
            // As RuleConditions.MatchesEverything: days or hours limit a rule too.
            bool everything = string.IsNullOrWhiteSpace(pattern.Text) && chosenApps().Count == 0 &&
                              days.SelectedIndex <= 0 && (timeCheck.IsChecked != true || start.SelectedTime == end.SelectedTime);
            catchAll.Visibility = everything ? Visibility.Visible : Visibility.Collapsed;
            string? error = PatternMatcher.Validate(string.IsNullOrWhiteSpace(pattern.Text) ? null : pattern.Text.Trim(), (PatternKind)Math.Max(0, kind.SelectedIndex));
            patternError.Text = error ?? "";
            patternError.Visibility = error is null ? Visibility.Collapsed : Visibility.Visible;
            dialog.IsPrimaryButtonEnabled = error is null && browser.SelectedIndex >= 0;
        }
        pattern.TextChanged += (_, _) => Validate();
        kind.SelectionChanged += (_, _) => Validate();
        browser.SelectionChanged += (_, _) => Validate();
        days.SelectionChanged += (_, _) => Validate();
        timeCheck.Click += (_, _) => Validate();
        start.SelectedTimeChanged += (_, _) => Validate();
        end.SelectedTimeChanged += (_, _) => Validate();
        validate = Validate;
        Validate();

        if (await w.ShowDialogAsync(dialog) != ContentDialogResult.Primary)
            return false;

        rule.Name = name.Text.Trim();
        rule.Remembered = false; // edited by hand now: "Always open" must not replace it
        rule.UrlPattern = string.IsNullOrWhiteSpace(pattern.Text) ? null : pattern.Text.Trim();
        rule.PatternKind = (PatternKind)kind.SelectedIndex;
        rule.SourceApps = chosenApps();
        rule.Days = (DayFilter)days.SelectedIndex;
        if (timeTouched)
        {
            bool timed = timeCheck.IsChecked == true && start.SelectedTime is not null && end.SelectedTime is not null;
            rule.StartTime = timed ? start.SelectedTime!.Value.ToString(@"hh\:mm") : null;
            rule.EndTime = timed ? end.SelectedTime!.Value.ToString(@"hh\:mm") : null;
        }
        rule.TargetBrowserId = browsers[browser.SelectedIndex].Id;
        rule.OpenPrivate = openPrivate.IsChecked == true;
        return true;
    }

    private static TimeSpan? ParseTime(string? value) =>
        RuleConditions.TryParseTime(value, out var t) ? t.ToTimeSpan() : null;
}
