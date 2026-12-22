using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Swivurl.App.Services;
using Swivurl.Core.Models;
using Swivurl.Core.Routing;
using static Swivurl.App.Services.Strings;

namespace Swivurl.App.Preferences;

internal static class LinksPage
{
    public static UIElement Build(SettingsWindow w)
    {
        var s = w.Settings;
        var page = Ui.Column(4);

        // ---- Tracking cleaner ----
        var cleaner = Ui.Expander(
            T("Remove tracking from links", "إزالة التتبع من الروابط"),
            T($"Strips utm_source, fbclid and {UrlCleaner.DefaultParameters.Count - 2} other tracking parameters before the link opens.",
              $"يحذف utm_source وfbclid و{UrlCleaner.DefaultParameters.Count - 2} معاملًا آخر للتتبع قبل فتح الرابط."),
            "\uEA18",
            Ui.Toggle(s.Cleaner.Enabled, on => { s.Cleaner.Enabled = on; w.Save(); }));
        cleaner.Items.Add(Ui.Card(T("Also remove", "إزالة أيضًا"), T("Comma separated", "مفصولة بفواصل"), null,
            Ui.CommitTextBox(string.Join(", ", s.Cleaner.ExtraParameters), "ref, source", text => { s.Cleaner.ExtraParameters = SplitList(text); w.Save(); })));
        cleaner.Items.Add(Ui.Card(T("Never remove", "عدم الإزالة أبدًا"), T("Built-in parameters a site needs", "معاملات مدمجة يحتاجها موقع ما"), null,
            Ui.CommitTextBox(string.Join(", ", s.Cleaner.DisabledParameters), "si", text => { s.Cleaner.DisabledParameters = SplitList(text); w.Save(); })));
        var builtIn = Ui.Ltr(string.Join("  ", UrlCleaner.DefaultParameters));
        builtIn.TextTrimming = TextTrimming.None;
        builtIn.TextWrapping = TextWrapping.Wrap;
        cleaner.Items.Add(new CommunityToolkit.WinUI.Controls.SettingsCard
        {
            Header = T("Built in", "المدمجة"),
            Description = builtIn,
        });
        page.Children.Add(cleaner);

        page.Children.Add(Ui.Card(
            T("Expand short links", "فك الروابط المختصرة"),
            T("Looks up where bit.ly, t.co and similar links lead, so your rules see the real site. Only the shortening service is contacted; it adds up to 2 seconds when it is slow.",
              "يعرف إلى أين تؤدي روابط bit.ly وt.co وأمثالها، لتُطبَّق قواعدك على الموقع الحقيقي. لا يتم الاتصال إلا بخدمة الاختصار، وقد يتأخر فتح الرابط حتى ثانيتين إذا كانت بطيئة."),
            "",
            Ui.Toggle(s.General.ExpandShortLinks, on => { s.General.ExpandShortLinks = on; w.Save(); })));

        page.Children.Add(Ui.Card(
            T("Skip redirect links", "تخطي روابط التحويل"),
            T("Google, Facebook, YouTube and similar redirects open the real site directly, read from the link itself. Microsoft Safe Links keeps its check; your rules still see the real site.",
              "روابط التحويل من Google وFacebook وYouTube وأمثالها تفتح الموقع الحقيقي مباشرة، وعنوانه يُقرأ من الرابط نفسه. يبقى فحص Microsoft Safe Links كما هو، وتُطبَّق قواعدك على الموقع الحقيقي."),
            "\uE8AB",
            Ui.Toggle(s.General.UnwrapRedirects, on => { s.General.UnwrapRedirects = on; w.Save(); })));

        var fromBrowsers = Ui.Card(
            T("Also for links copied in a browser", "للروابط المنسوخة داخل متصفح أيضًا"),
            T("Show the bar when you copy a link inside a browser too, to open it in another one.",
              "أظهر الشريط أيضًا عند نسخ رابط داخل متصفح، لفتحه في متصفح آخر."),
            "\uE737",
            Ui.Toggle(s.General.OfferCopiedLinksFromBrowsers, on => { s.General.OfferCopiedLinksFromBrowsers = on; w.Save(); }));
        fromBrowsers.IsEnabled = s.General.OfferCopiedLinks;
        page.Children.Add(Ui.Card(
            T("Offer to open copied links", "اقتراح فتح الروابط المنسوخة"),
            T("After you copy a link, a small bar in the corner of the screen opens it in the browser you click. Works while Swivurl runs in the tray; copies from password managers are ignored.",
              "بعد نسخ رابط، يظهر شريط صغير في زاوية الشاشة يفتحه في المتصفح الذي تضغط عليه. يعمل أثناء تشغيل Swivurl في منطقة الإشعارات، ويتجاهل ما يُنسخ من مديري كلمات المرور."),
            "\uE8C8",
            Ui.Toggle(s.General.OfferCopiedLinks, on => { s.General.OfferCopiedLinks = on; fromBrowsers.IsEnabled = on; w.Save(); })));
        page.Children.Add(fromBrowsers);

        // ---- Rewrite rules ----
        page.Children.Add(Ui.Section(T("Rewrite links", "إعادة كتابة الروابط")));
        page.Children.Add(Ui.Text(T(
            "Change a link before it is routed, e.g. open Zoom and Teams meetings in their apps instead of the browser.",
            "غيّر الرابط قبل توجيهه، مثل فتح اجتماعات Zoom وTeams في تطبيقاتها بدل المتصفح."), secondary: true));

        var templates = new MenuFlyout();
        string[] templateNames =
        [
            T("Zoom → desktop app", "Zoom ← تطبيق سطح المكتب"),
            T("Teams meeting → desktop app", "اجتماع Teams ← تطبيق سطح المكتب"),
            // Only Latin words, so this one runs left to right in Arabic too, arrow included.
            T("Reddit → old.reddit.com", "Reddit → old.reddit.com"),
        ];
        var templateRules = UrlRewriter.Templates();
        for (int i = 0; i < templateRules.Count; i++)
        {
            int index = i;
            string name = index < templateNames.Length ? templateNames[index] : templateRules[index].Name;
            var item = new MenuFlyoutItem { Text = name };
            item.Click += (_, _) =>
            {
                // A fresh copy each time, switched on: choosing a template means wanting it.
                var rule = UrlRewriter.Templates()[index];
                rule.Name = name;
                rule.Enabled = true;
                s.RewriteRules.Add(rule);
                w.Save();
                w.Refresh();
            };
            templates.Items.Add(item);
        }
        var rewriteActions = Ui.Row(
            Ui.Button(Add, async () =>
            {
                var rule = new RewriteRule();
                if (await EditRewriteAsync(w, rule)) { s.RewriteRules.Add(rule); w.Save(); w.Refresh(); }
            }, "\uE710"),
            new DropDownButton { Content = T("From a template", "من قالب"), Flyout = templates });
        rewriteActions.Margin = new Thickness(0, 8, 0, 8);
        page.Children.Add(rewriteActions);

        foreach (var rule in s.RewriteRules)
        {
            var description = Ui.Column(2, Ui.Ltr(rule.Pattern), Ui.Ltr($"{LtrArrow} {rule.Replacement}"));
            page.Children.Add(new CommunityToolkit.WinUI.Controls.SettingsCard
            {
                Header = rule.Name.Length > 0 ? rule.Name : rule.Pattern,
                Description = description,
                Content = Ui.Row(Ui.Toggle(rule.Enabled, on => { rule.Enabled = on; w.Save(); }),
                    Ui.ListActions(s.RewriteRules, rule, () => { w.Save(); w.Refresh(); },
                        edit: async () => { if (await EditRewriteAsync(w, rule)) { w.Save(); w.Refresh(); } },
                        delete: async () =>
                        {
                            if (!await w.ConfirmAsync(T("Delete this rule?", "حذف هذه القاعدة؟"), rule.Name.Length > 0 ? rule.Name : rule.Pattern, Delete))
                                return;
                            s.RewriteRules.Remove(rule); w.Save(); w.Refresh();
                        })),
            });
        }

        // ---- File rules ----
        page.Children.Add(Ui.Section(T("Open files with an app", "فتح الملفات بتطبيق")));
        page.Children.Add(Ui.Text(T(
            "Links to these file types skip the browser, e.g. PDFs in your PDF reader.",
            "روابط هذه الأنواع من الملفات لا تمر على المتصفح، مثل ملفات PDF في قارئ PDF."), secondary: true));

        var addFile = Ui.Button(Add, async () =>
        {
            var rule = new FileRule();
            if (await EditFileRuleAsync(w, rule)) { s.FileRules.Add(rule); w.Save(); w.Refresh(); }
        }, "\uE710");
        addFile.Margin = new Thickness(0, 8, 0, 8);
        page.Children.Add(addFile);

        foreach (var rule in s.FileRules)
        {
            page.Children.Add(new CommunityToolkit.WinUI.Controls.SettingsCard
            {
                Header = rule.Name.Length > 0 ? rule.Name : rule.Extensions,
                Description = Ui.Column(2, Ui.Ltr(rule.Extensions), Ui.Ltr($"{LtrArrow} {rule.AppPath}")),
                Content = Ui.Row(Ui.Toggle(rule.Enabled, on => { rule.Enabled = on; w.Save(); }),
                    Ui.ListActions(s.FileRules, rule, () => { w.Save(); w.Refresh(); },
                        edit: async () => { if (await EditFileRuleAsync(w, rule)) { w.Save(); w.Refresh(); } },
                        delete: async () =>
                        {
                            if (!await w.ConfirmAsync(T("Delete this rule?", "حذف هذه القاعدة؟"), rule.Name.Length > 0 ? rule.Name : rule.Extensions, Delete))
                                return;
                            s.FileRules.Remove(rule); w.Save(); w.Refresh();
                        })),
            });
        }

        return page;
    }

    private static List<string> SplitList(string text) =>
        [.. text.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase)];

    private static async Task<bool> EditRewriteAsync(SettingsWindow w, RewriteRule rule)
    {
        var name = Ui.TextBox(T("Name", "الاسم"), rule.Name, Optional);
        var pattern = Ui.TextBox(T("Pattern (regular expression)", "النمط (تعبير نمطي)"), rule.Pattern, @"^https?://(www\.)?example\.com/(.*)$", ltr: true);
        var replacement = Ui.TextBox(T("Replace with ($1, $2 … are the groups)", $"الاستبدال بـ ({Ltr("$1, $2 …")} هي المجموعات)"), rule.Replacement, "https://example.org/$2", ltr: true);
        var sample = Ui.TextBox(T("Try it", "جرّبه"), "", "https://www.example.com/page", ltr: true);
        var output = Ui.Ltr("");
        output.TextWrapping = TextWrapping.Wrap;
        output.TextTrimming = TextTrimming.None;
        var error = new TextBlock { FontSize = 12, Style = Ui.Style("SwCriticalText"), TextWrapping = TextWrapping.Wrap };

        var form = Ui.Column(12, name, pattern, replacement, error, sample, output);
        form.MinWidth = 460;
        var dialog = w.Dialog(T("Rewrite rule", "قاعدة إعادة كتابة"), form, Strings.Save);

        void Update()
        {
            string? problem = pattern.Text.Length == 0 ? null : PatternMatcher.Validate(pattern.Text, PatternKind.Regex);
            error.Text = problem ?? "";
            error.Visibility = problem is null ? Visibility.Collapsed : Visibility.Visible; // no empty gap in the form
            dialog.IsPrimaryButtonEnabled = problem is null && pattern.Text.Length > 0 && replacement.Text.Length > 0;
            output.Text = "";
            if (problem is null && pattern.Text.Length > 0 && sample.Text.Length > 0)
            {
                var test = new RewriteRule { Pattern = pattern.Text, Replacement = replacement.Text };
                var result = UrlRewriter.Rewrite(sample.Text.Trim(), new[] { test });
                output.Text = result.Rule is null
                    ? T("No change (no match, or the result is not allowed)", "بدون تغيير (لا تطابق، أو النتيجة غير مسموح بها)")
                    : $"{LtrArrow} {result.Url}";
            }
        }
        pattern.TextChanged += (_, _) => Update();
        replacement.TextChanged += (_, _) => Update();
        sample.TextChanged += (_, _) => Update();
        Update();

        if (await w.ShowDialogAsync(dialog) != ContentDialogResult.Primary)
            return false;
        rule.Name = name.Text.Trim();
        rule.Pattern = pattern.Text;
        rule.Replacement = replacement.Text;
        return true;
    }

    private static async Task<bool> EditFileRuleAsync(SettingsWindow w, FileRule rule)
    {
        var name = Ui.TextBox(T("Name", "الاسم"), rule.Name, Optional);
        var extensions = Ui.TextBox(T("File types", "أنواع الملفات"), rule.Extensions, ".pdf, .docx", ltr: true);
        var app = Ui.TextBox(T("App", "التطبيق"), rule.AppPath, @"C:\Program Files\…\app.exe", ltr: true);
        var browse = Ui.Button(Browse, async () =>
        {
            if (await w.PickFileAsync(".exe") is { } picked) app.Text = picked;
        });
        var args = Ui.TextBox(T("Extra arguments", "معاملات إضافية"), rule.ExtraArguments, Optional, ltr: true);

        var form = Ui.Column(12, name, extensions, app, browse, args);
        form.MinWidth = 440;
        var problem = Ui.ProgramProblemText();
        form.Children.Add(problem);
        // "*" or "." name no file type: the rule would never be used, so say so instead of saving it.
        var typeProblem = new TextBlock
        {
            Text = T("Write file types like .pdf or docx.", $"اكتب أنواع الملفات مثل {Ltr(".pdf")} أو {Ltr("docx")}."),
            FontSize = 12, TextWrapping = TextWrapping.Wrap, Style = Ui.Style("SwCriticalText"), Visibility = Visibility.Collapsed,
        };
        form.Children.Insert(form.Children.IndexOf(extensions) + 1, typeProblem);
        var dialog = w.Dialog(T("Open files with an app", "فتح الملفات بتطبيق"), form, Strings.Save);
        void Validate()
        {
            bool typesOk = FileRuleMatcher.Extensions(extensions.Text).Any();
            typeProblem.Visibility = typesOk || extensions.Text.Trim().Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            dialog.IsPrimaryButtonEnabled = typesOk && app.Text.Trim().Length > 0 && Ui.ShowProgramProblem(problem, app.Text);
        }
        extensions.TextChanged += (_, _) => Validate();
        app.TextChanged += (_, _) => Validate();
        Validate();

        if (await w.ShowDialogAsync(dialog) != ContentDialogResult.Primary)
            return false;
        rule.Name = name.Text.Trim();
        rule.Extensions = extensions.Text.Trim();
        rule.AppPath = app.Text.Trim().Trim('"');
        rule.ExtraArguments = string.IsNullOrWhiteSpace(args.Text) ? null : args.Text.Trim();
        return true;
    }
}
