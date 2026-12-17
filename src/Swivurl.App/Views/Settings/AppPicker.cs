using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Swivurl.App.Services;
using Swivurl.Core.Platform;
using static Swivurl.App.Services.Strings;

namespace Swivurl.App.Preferences;

/// <summary>
/// Choosing the apps a rule applies to. A search box suggests the apps links came from (from the history)
/// and the apps open now, each with its icon; any other name can still be typed and added with Enter.
/// Suggestions are gathered once per editor, off the UI thread.
/// </summary>
internal static class AppPicker
{
    /// <summary>
    /// Chips for the chosen apps and a box to add more. <paramref name="read"/> returns the chosen names;
    /// <paramref name="changed"/> runs whenever an app is added or removed.
    /// </summary>
    public static UIElement Multi(SettingsWindow w, string header, IEnumerable<string> initial, out Func<List<string>> read, Action? changed = null)
    {
        var chosen = initial.Select(SourceAppCatalog.Normalize).Where(n => n.Length > 0).Distinct().ToList();
        read = () => [.. chosen];

        var source = new Suggestions(w);
        var chips = new WrapPanel { HorizontalSpacing = 6, VerticalSpacing = 6 };
        var hint = new TextBlock { Text = T("Any app", "أي تطبيق"), Style = Ui.Style("SwSecondaryText"), FontSize = 12 };
        var box = new AutoSuggestBox
        {
            PlaceholderText = T("Add an app: pick one, or type its name and press Enter", "أضف تطبيقًا: اختر واحدًا، أو اكتب اسمه واضغط Enter"),
            UpdateTextOnSelect = false,
            QueryIcon = new SymbolIcon(Symbol.Add),
        };

        void Redraw()
        {
            chips.Children.Clear();
            foreach (var name in chosen)
                chips.Children.Add(Chip(source, name, () => { chosen.Remove(name); Redraw(); }));
            chips.Visibility = chosen.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            hint.Visibility = chosen.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
            changed?.Invoke();
        }

        Wire(box, source, () => chosen, name =>
        {
            if (!chosen.Contains(name)) chosen.Add(name);
            box.Text = "";
            Redraw();
        });
        source.Loaded += Redraw; // chips get their icons once the running apps are known
        Redraw();

        var label = new TextBlock { Text = header, Margin = new Thickness(0, 0, 0, 2) };
        return Ui.Column(6, label, hint, chips, box);
    }

    /// <summary>A single-app box (the rule tester). Its Text is the chosen process name.</summary>
    public static AutoSuggestBox Single(SettingsWindow w, string placeholder)
    {
        var box = new AutoSuggestBox { PlaceholderText = placeholder, UpdateTextOnSelect = false };
        Wire(box, new Suggestions(w), () => [], name => box.Text = name);
        return box;
    }

    private static void Wire(AutoSuggestBox box, Suggestions source, Func<List<string>> taken, Action<string> pick)
    {
        void Show()
        {
            string q = box.Text.Trim();
            var items = source.Apps
                .Where(a => !taken().Contains(a.Name))
                .Where(a => q.Length == 0 || a.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || a.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase))
                .Select(a => (object)Item(a))
                .ToList();
            box.ItemsSource = items;
            box.IsSuggestionListOpen = items.Count > 0 && box.FocusState != FocusState.Unfocused;
        }

        source.Loaded += () => { if (box.FocusState != FocusState.Unfocused) Show(); };
        box.GotFocus += (_, _) => Show();
        box.TextChanged += (_, e) => { if (e.Reason == AutoSuggestionBoxTextChangeReason.UserInput) Show(); };
        box.QuerySubmitted += (_, e) =>
        {
            string name = e.ChosenSuggestion is FrameworkElement { Tag: SourceAppInfo app }
                ? app.Name
                : SourceAppCatalog.Normalize(e.QueryText);
            if (name.Length > 0)
                pick(name);
            box.IsSuggestionListOpen = false;
        };
    }

    private static Grid Item(SourceAppInfo app)
    {
        var details = new List<string> { app.Name };
        if (app.Running) details.Add(T("open now", "مفتوح الآن"));
        if (app.Links > 0) details.Add(app.Links == 1 ? T("1 link", "رابط واحد") : T($"{app.Links} links", $"{app.Links} روابط"));

        var text = Ui.Column(0,
            new TextBlock { Text = app.DisplayName, TextTrimming = TextTrimming.CharacterEllipsis },
            new TextBlock
            {
                Text = string.Join(" · ", details),
                FontSize = 12,
                Style = Ui.Style("SwSecondaryText"),
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
        var grid = new Grid { Tag = app, ColumnSpacing = 12, Padding = new Thickness(0, 4, 0, 4) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var icon = AppIcon(app.ExePath, 24);
        icon.VerticalAlignment = VerticalAlignment.Center;
        grid.Children.Add(icon);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        return grid;
    }

    private static Border Chip(Suggestions source, string name, Action remove)
    {
        var app = source.Apps.FirstOrDefault(a => a.Name == name);
        var remover = Ui.IconButton("\uE711", T($"Remove {SourceAppDetector.FriendlyName(name)}", $"إزالة {SourceAppDetector.FriendlyName(name)}"), remove);
        remover.Width = 24;
        remover.Height = 24;
        var row = Ui.Row(AppIcon(app?.ExePath, 16), new TextBlock { Text = SourceAppDetector.FriendlyName(name), VerticalAlignment = VerticalAlignment.Center }, remover);
        row.Spacing = 6;
        var chip = Ui.Themed<Border>("Border", ("Background", "SubtleFillColorSecondaryBrush"), ("BorderBrush", "CardStrokeColorDefaultBrush"));
        chip.Child = row;
        chip.Padding = new Thickness(10, 2, 2, 2);
        chip.CornerRadius = new CornerRadius(14);
        chip.BorderThickness = new Thickness(1);
        ToolTipService.SetToolTip(chip, name);
        return chip;
    }

    private static FrameworkElement AppIcon(string? exePath, double size)
    {
        var fallback = Ui.Icon("\uECAA", size * 0.8); // generic app glyph
        if (exePath is null)
            return new Border { Width = size, Height = size, Child = fallback };
        var image = new Image { Width = size, Height = size };
        var holder = new Border { Width = size, Height = size, Child = fallback };
        _ = SetAsync();
        return holder;

        async Task SetAsync()
        {
            if (await IconCache.GetAsync(exePath) is { } src)
            {
                image.Source = src;
                holder.Child = image;
            }
        }
    }

    /// <summary>The suggestion list, filled in the background; <see cref="Loaded"/> fires on the UI thread.</summary>
    private sealed class Suggestions
    {
        public List<SourceAppInfo> Apps { get; private set; } = [];
        public event Action? Loaded;

        // The rules page rebuilds on every edit and move; one look at the history and the open windows
        // serves all pickers built within a few seconds.
        private static Task<List<SourceAppInfo>>? s_shared;
        private static DateTime s_sharedAt;

        public Suggestions(SettingsWindow w)
        {
            var queue = w.DispatcherQueue;
            var history = w.Host.History;
            if (s_shared is null || DateTime.UtcNow - s_sharedAt > TimeSpan.FromSeconds(10))
            {
                s_shared = Task.Run(() => SourceAppCatalog.Suggest(history.Read(1000), SourceAppCatalog.RunningWindowApps()));
                s_sharedAt = DateTime.UtcNow;
            }
            var load = s_shared;
            _ = load.ContinueWith(t =>
            {
                if (t.IsCompletedSuccessfully)
                    queue.TryEnqueue(() =>
                    {
                        Apps = t.Result;
                        Loaded?.Invoke();
                    });
            }, TaskScheduler.Default);
        }
    }
}

/// <summary>Lays children out left to right and wraps to a new line when the row is full.</summary>
internal sealed partial class WrapPanel : Panel
{
    public double HorizontalSpacing { get; set; }
    public double VerticalSpacing { get; set; }

    /// <summary>Gives every child the width of the widest one, so wrapped rows line up in columns.</summary>
    public bool UniformWidth { get; set; }

    private double _uniform;

    private double ItemWidth(UIElement child) => UniformWidth ? _uniform : child.DesiredSize.Width;

    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size available)
    {
        double x = 0, y = 0, line = 0, width = 0;
        _uniform = 0;
        foreach (var child in Children)
        {
            child.Measure(new Windows.Foundation.Size(available.Width, double.PositiveInfinity));
            _uniform = Math.Max(_uniform, child.DesiredSize.Width);
        }
        foreach (var child in Children)
        {
            var d = new Windows.Foundation.Size(ItemWidth(child), child.DesiredSize.Height);
            if (x > 0 && x + d.Width > available.Width)
            {
                y += line + VerticalSpacing;
                x = line = 0;
            }
            x += d.Width + HorizontalSpacing;
            line = Math.Max(line, d.Height);
            width = Math.Max(width, x - HorizontalSpacing);
        }
        return new Windows.Foundation.Size(double.IsInfinity(available.Width) ? width : Math.Min(width, available.Width), y + line);
    }

    protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size final)
    {
        double x = 0, y = 0, line = 0;
        foreach (var child in Children)
        {
            var d = new Windows.Foundation.Size(ItemWidth(child), child.DesiredSize.Height);
            if (x > 0 && x + d.Width > final.Width)
            {
                y += line + VerticalSpacing;
                x = line = 0;
            }
            child.Arrange(new Windows.Foundation.Rect(x, y, d.Width, d.Height));
            x += d.Width + HorizontalSpacing;
            line = Math.Max(line, d.Height);
        }
        return final;
    }
}
