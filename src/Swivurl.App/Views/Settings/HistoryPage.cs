using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Swivurl.App.Services;
using Swivurl.Core.Ipc;
using Swivurl.Core.Models;
using Swivurl.Core.Platform;
using Windows.ApplicationModel.DataTransfer;
using static Swivurl.App.Services.Strings;

namespace Swivurl.App.Preferences;

internal static class HistoryPage
{
    private const int Shown = 200;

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

        var entries = w.Host.History.Read(Shown);
        var list = Ui.Column(0);
        var search = new AutoSuggestBox
        {
            PlaceholderText = T("Search history", "البحث في السجل"),
            QueryIcon = new SymbolIcon(Symbol.Find),
            MinWidth = 300,
        };
        search.TextChanged += (_, _) => Fill(w, list, entries, search.Text);

        var clear = Ui.Button(T("Clear history", "مسح السجل"), async () =>
        {
            if (!await w.ConfirmAsync(T("Clear history?", "مسح السجل؟"), T("This can't be undone.", "لا يمكن التراجع عن ذلك."), T("Clear", "مسح")))
                return;
            w.Host.History.Clear();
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
        var shown = entries.Where(e => filter.Length == 0
            || e.Url.Contains(filter, StringComparison.OrdinalIgnoreCase)
            || e.Target?.Contains(filter, StringComparison.OrdinalIgnoreCase) == true
            || e.SourceApp?.Contains(filter, StringComparison.OrdinalIgnoreCase) == true).ToList();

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

        for (int i = 0; i < shown.Count; i++)
        {
            var entry = shown[i];
            list.Children.Add(Row(w, entry, divider: i > 0));
        }
    }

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

        string host = Uri.TryCreate(entry.Url, UriKind.Absolute, out var uri) && uri.Host.Length > 0 ? uri.Host : entry.Url;
        var info = new List<string>();
        if (entry.Target is not null) info.Add($"{Arrow} {entry.Target}");
        if (entry.SourceApp is not null) info.Add(FromApp(SourceAppDetector.FriendlyName(entry.SourceApp)));
        if (entry.RuleName is not null) info.Add(T($"rule \"{entry.RuleName}\"", $"القاعدة \"{entry.RuleName}\""));

        var text = Ui.Column(1,
            new TextBlock { Text = host, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Style = Ui.Style("SwText") },
            Ui.Ltr(entry.Url),
            Ui.Text(string.Join("  ·  ", info), secondary: true, size: 12));
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        var actions = Ui.Row(
            Ui.IconButton("", CopyLink.Replace(" (Ctrl+C)", ""), () =>
            {
                var package = new DataPackage();
                package.SetText(entry.Url);
                Clipboard.SetContent(package);
            }),
            Ui.IconButton("", T("Open again", "فتح مرة أخرى"), () => w.Host.Handle(new LaunchRequest { Url = entry.Url, OriginalUrl = entry.Url })));
        actions.Spacing = 0;
        Grid.SetColumn(actions, 2);
        grid.Children.Add(actions);
        return grid;
    }
}
