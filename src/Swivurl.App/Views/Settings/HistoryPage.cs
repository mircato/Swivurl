using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Swivurl.App.Services;
using Swivurl.Core.Ipc;
using Swivurl.Core.Models;
using Swivurl.Core.Routing;
using Swivurl.Core.Platform;
using Windows.ApplicationModel.DataTransfer;
using static Swivurl.App.Services.Strings;

namespace Swivurl.App.Preferences;

internal static class HistoryPage
{
    /// <summary>Rows built at a time. The page scrolls inside the settings window, where a list cannot
    /// virtualize, so a long history is shown in pages instead of thousands of rows at once.</summary>
    private const int PageSize = 100;

    public static UIElement Build(SettingsWindow w)
    {
        var s = w.Settings;
        var page = Ui.Column(4);

        var max = new NumberBox
        {
            Value = s.History.MaxEntries,
            Minimum = 10,
            Maximum = 5000,
            SmallChange = 50,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
            MinWidth = 120,
        };
        max.ValueChanged += (_, e) =>
        {
            if (!double.IsNaN(e.NewValue))
            {
                s.History.MaxEntries = (int)e.NewValue;
                w.Save();
            }
        };

        page.Children.Add(Ui.Card(
            T("Keep history", "حفظ السجل"),
            T("Stored only on this PC. Used to reopen links you closed by mistake.", "يُحفظ على هذا الجهاز فقط. مفيد لإعادة فتح رابط أغلقته بالخطأ."),
            "",
            Ui.Toggle(s.History.Enabled, on => { s.History.Enabled = on; w.Save(); })));
        page.Children.Add(Ui.Card(T("Links to keep", "عدد الروابط المحفوظة"), null, "", max));

        // All of the kept history, so search finds old links too; reading it is fast, building rows is not.
        var entries = w.Host.History.Read(Math.Max(s.History.MaxEntries, 1));
        var list = Ui.Column(0);
        var search = new AutoSuggestBox
        {
            PlaceholderText = T("Search history", "البحث في السجل"),
            QueryIcon = new SymbolIcon(Symbol.Find),
            MinWidth = 300,
        };
        // Wait for a pause in typing instead of rebuilding the list on every key.
        var debounce = w.DispatcherQueue.CreateTimer();
        debounce.Interval = TimeSpan.FromMilliseconds(200);
        debounce.IsRepeating = false;
        debounce.Tick += (_, _) => Fill(w, list, entries, search.Text.Trim());
        search.TextChanged += (_, _) => { debounce.Stop(); debounce.Start(); };

        var clear = Ui.Button(T("Clear history", "مسح السجل"), async () =>
        {
            if (!await w.ConfirmAsync(T("Clear history?", "مسح السجل؟"), T("This can't be undone.", "لا يمكن التراجع عن ذلك."), T("Clear", "مسح")))
                return;
            if (!w.Host.History.Clear())
            {
                await w.ConfirmAsync(T("History not cleared", "لم يُمسح السجل"),
                    T("The history file is in use. Try again in a moment.", "ملف السجل قيد الاستخدام. حاول مرة أخرى بعد قليل."), T("OK", "حسنًا"));
                return;
            }
            w.Refresh();
        }, "");
        clear.IsEnabled = entries.Count > 0;

        var tools = new Grid { Margin = new Thickness(0, 20, 0, 8), ColumnSpacing = 8 };
        tools.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        tools.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        search.HorizontalAlignment = HorizontalAlignment.Left;
        tools.Children.Add(search);
        Grid.SetColumn(clear, 1);
        tools.Children.Add(clear);
        page.Children.Add(tools);

        page.Children.Add(new Border
        {
            Style = Ui.Style("SwCard"),
            Child = list,
        });
        Fill(w, list, entries, "");
        return page;
    }

    private static void Fill(SettingsWindow w, StackPanel list, List<HistoryEntry> entries, string filter)
    {
        list.Children.Clear();
        var shown = filter.Length == 0 ? entries : entries.Where(e => Matches(e, filter)).ToList();

        if (shown.Count == 0)
        {
            list.Children.Add(new TextBlock
            {
                Text = entries.Count == 0 ? T("No links yet.", "لا توجد روابط بعد.") : T("Nothing matches.", "لا توجد نتائج."),
                Margin = new Thickness(16, 20, 16, 20),
                HorizontalAlignment = HorizontalAlignment.Center,
                Style = Ui.Style("SwSecondaryText"),
            });
            return;
        }
        AddPage(w, list, shown, 0);
    }

    private static void AddPage(SettingsWindow w, StackPanel list, List<HistoryEntry> shown, int from)
    {
        int to = Math.Min(shown.Count, from + PageSize);
        for (int i = from; i < to; i++)
            list.Children.Add(Row(w, shown[i], divider: i > 0));
        if (to >= shown.Count)
            return;

        int left = shown.Count - to;
        Button? more = null;
        more = Ui.Button(T($"Show more ({left:N0} left)", $"عرض المزيد (متبقٍ {left:N0})"), () =>
        {
            list.Children.Remove(more);
            AddPage(w, list, shown, to);
        });
        more.HorizontalAlignment = HorizontalAlignment.Center;
        more.Margin = new Thickness(0, 8, 0, 12);
        list.Children.Add(more);
    }

    /// <summary>The link, where it opened, the app (by process or friendly name) and the rule.</summary>
    private static bool Matches(HistoryEntry e, string filter) =>
        e.Url.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || e.Target?.Contains(filter, StringComparison.OrdinalIgnoreCase) == true
        || e.RuleName?.Contains(filter, StringComparison.OrdinalIgnoreCase) == true
        || (e.SourceApp is { } app && (app.Contains(filter, StringComparison.OrdinalIgnoreCase)
            || SourceAppDetector.FriendlyName(app).Contains(filter, StringComparison.OrdinalIgnoreCase)));

    private static UIElement Row(SettingsWindow w, HistoryEntry entry, bool divider)
    {
        var grid = new Grid { Padding = new Thickness(16, 8, 8, 8), ColumnSpacing = 16 };
        if (divider)
        {
            grid.Style = Ui.Style("SwDividerGrid");
        }
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(92) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var local = entry.Time.ToLocalTime();
        string when = local.Date == DateTime.Today ? local.ToString("t", Culture) : local.ToString("d MMM", Culture);
        var time = Ui.Text(when, secondary: true, size: 12);
        time.VerticalAlignment = VerticalAlignment.Center;
        grid.Children.Add(time);

        // A local page has no host: its file name is the title, so the row does not show the link twice.
        // A Safe Links link is titled by the site inside it, not by Microsoft's scanner.
        string host = !Uri.TryCreate(RedirectUnwrapper.Target(entry.Url), UriKind.Absolute, out var uri) ? entry.Url
            : uri.Host.Length > 0 ? uri.Host
            : uri.IsFile && Path.GetFileName(uri.LocalPath) is { Length: > 0 } file ? file
            : entry.Url;
        var info = new List<string>();
        if (entry.Target is not null) info.Add($"{Arrow} {entry.Target}");
        if (entry.SourceApp is not null) info.Add(FromApp(SourceAppDetector.FriendlyName(entry.SourceApp)));
        if (entry.RuleName is not null) info.Add(T($"rule \"{entry.RuleName}\"", $"القاعدة \"{entry.RuleName}\""));

        var text = Ui.Column(1,
            // Read in the host's own direction, like the link under it: "localhost:3000" or a file name must
            // not be reordered in Arabic, while the row keeps its right-to-left alignment.
            new TextBlock
            {
                Text = host, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Style = Ui.Style("SwText"),
                TextReadingOrder = TextReadingOrder.DetectFromContent,
            },
            Ui.Ltr(entry.Url),
            Ui.Text(string.Join("  ·  ", info), secondary: true, size: 12));
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        Button? copy = null;
        copy = Ui.IconButton("", CopyLinkLabel, () =>
        {
            var package = new DataPackage();
            package.SetText(entry.Url);
            try
            {
                Clipboard.SetContent(package);
                if (copy!.Content is FontIcon icon) icon.Glyph = "\uE73E"; // checkmark: copied
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                w.Notify(Strings.CopyFailed, InfoBarSeverity.Warning); // another app holds the clipboard
            }
        });
        var actions = Ui.Row(
            copy,
            Ui.IconButton("", T("Open again", "فتح مرة أخرى"), () =>
            {
                // A link a rewrite rule turned into an app link (zoommtg:, msteams:) goes back to that app:
                // no browser can open it, so the picker would only fail.
                if (!Core.Routing.RoutePlanner.IsBrowsable(entry.Url))
                {
                    OpenWithWindows(w, entry);
                    return;
                }
                w.Host.Handle(new LaunchRequest
                {
                    Url = entry.Url,
                    OriginalUrl = entry.Url,
                    // Routed as the first time: the same app for app rules, and the browser it went to suggested.
                    SourceApp = entry.SourceApp,
                    SuggestedBrowserId = w.Settings.Browsers.FirstOrDefault(b => !b.Hidden && b.Name == entry.Target)?.Id,
                });
            }));
        actions.Spacing = 0;
        Grid.SetColumn(actions, 2);
        grid.Children.Add(actions);
        return grid;
    }

    private static void OpenWithWindows(SettingsWindow w, HistoryEntry entry)
    {
        try
        {
            if (!Uri.TryCreate(entry.Url, UriKind.Absolute, out var link) || !ProtocolAssociation.HasHandler(link.Scheme))
            {
                w.Notify(T("No app on this PC opens this kind of link.", "لا يوجد تطبيق على هذا الجهاز يفتح هذا النوع من الروابط."), InfoBarSeverity.Warning);
                return;
            }
            Core.Launching.RouteExecutor.Start(Core.Launching.LaunchCommandBuilder.ForExternal(entry.Url));
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or ArgumentException or InvalidOperationException)
        {
            Core.Diagnostics.Log.Error("Could not open a link from the history", ex);
            w.Notify(OpenFailed(entry.Target ?? "Windows"), InfoBarSeverity.Error);
        }
    }
}
