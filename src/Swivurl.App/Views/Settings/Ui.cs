using CommunityToolkit.WinUI.Controls;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Swivurl.App.Services;

namespace Swivurl.App.Preferences;

/// <summary>
/// Small factory for the settings pages. The pages are built in code so every string comes from
/// <see cref="Strings"/> and nothing depends on reflection-based binding.
/// </summary>
internal static class Ui
{
    public static FontIcon Icon(string glyph, double size = 16) => new() { Glyph = glyph, FontSize = size };

    public static StackPanel Page() => new() { Spacing = 4, Padding = new Thickness(36, 8, 36, 36), MaxWidth = 1000 };

    public static TextBlock Section(string text) => new()
    {
        Text = text,
        Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"],
        Margin = new Thickness(1, 22, 0, 6),
    };

    /// <summary>
    /// Text in the window's direction. UseFlowDirection matters in Arabic: lines that begin with a Latin
    /// word ("Microsoft Edge · من …") would otherwise be laid out left-to-right and read backwards.
    /// </summary>
    /// <summary>Warning under a program field; filled by <see cref="ShowProgramProblem"/>.</summary>
    public static TextBlock ProgramProblemText()
    {
        var text = Themed<TextBlock>("TextBlock", ("Foreground", "SystemFillColorCriticalBrush"));
        text.TextWrapping = TextWrapping.Wrap;
        text.Visibility = Visibility.Collapsed;
        return text;
    }

    /// <summary>
    /// An element whose brushes are {ThemeResource} references, as in XAML. Looking a brush up in
    /// Application.Current.Resources from code gets Windows' theme, so a window set to the other theme
    /// in Swivurl's settings would show it in the wrong colours.
    /// </summary>
    public static T Themed<T>(string tag, params (string Property, string Key)[] brushes) where T : FrameworkElement
    {
        string attributes = string.Concat(brushes.Select(b => $" {b.Property}=\"{{ThemeResource {b.Key}}}\""));
        return (T)Microsoft.UI.Xaml.Markup.XamlReader.Load(
            $"<{tag} xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"{attributes} />");
    }

    /// <summary>Shows why the program cannot open links; true when it can.</summary>
    public static bool ShowProgramProblem(TextBlock warning, string? path)
    {
        var problem = Swivurl.Core.Launching.LaunchCommandBuilder.ProblemWith(path);
        warning.Text = problem switch
        {
            Swivurl.Core.Launching.ProgramProblem.Swivurl => Strings.T("This is Swivurl itself: it would send the link back to Swivurl, again and again.", "هذا هو Swivurl نفسه: سيعيد الرابط إلى Swivurl مرة بعد مرة."),
            Swivurl.Core.Launching.ProgramProblem.Script => Strings.T("Batch files (.bat, .cmd) can't open links safely: characters in a link could run commands. Choose the program itself.", $"لا يمكن لملفات الأوامر الدفعية ({Strings.Ltr(".bat")} و{Strings.Ltr(".cmd")}) فتح الروابط بأمان: قد تُنفَّذ أحرف في الرابط كأوامر. اختر البرنامج نفسه."),
            _ => "",
        };
        warning.Visibility = warning.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        return warning.Text.Length == 0;
    }

    public static TextBlock Text(string text, bool secondary = false, double size = 14) => new()
    {
        Text = text,
        FontSize = size,
        TextWrapping = TextWrapping.Wrap,
        TextReadingOrder = TextReadingOrder.UseFlowDirection,
        Style = secondary ? Style("SwSecondaryText") : Style("SwText"),
    };

    /// <summary>
    /// Paths, URLs and patterns. Their characters read left-to-right (detected from the content), but the
    /// block keeps the window's alignment, so in Arabic they line up on the right with the other text.
    /// </summary>
    public static TextBlock Ltr(string text, bool secondary = true, double size = 12) => new()
    {
        Text = text,
        FontSize = size,
        TextReadingOrder = TextReadingOrder.DetectFromContent,
        TextWrapping = TextWrapping.NoWrap,
        TextTrimming = TextTrimming.CharacterEllipsis,
        Style = secondary ? Style("SwSecondaryText") : Style("SwText"),
    };

    /// <summary>One of the Sw* styles in App.xaml (theme-aware colors).</summary>
    public static Style Style(string key) => (Style)Application.Current.Resources[key];

    public static SettingsCard Card(string header, string? description, string? glyph, object? content = null) => new()
    {
        Header = header,
        Description = description!,
        HeaderIcon = glyph is null ? null! : Icon(glyph),
        Content = content!,
    };

    public static SettingsExpander Expander(string header, string? description, string? glyph, object? content = null) => new()
    {
        Header = header,
        Description = description!,
        HeaderIcon = glyph is null ? null! : Icon(glyph),
        Content = content!,
    };

    public static ToggleSwitch Toggle(bool value, Action<bool> changed)
    {
        var toggle = new ToggleSwitch { IsOn = value, OnContent = Strings.On, OffContent = Strings.Off, MinWidth = 0 };
        toggle.Toggled += (_, _) => changed(toggle.IsOn);
        return toggle;
    }

    public static ComboBox Combo(string[] labels, int selected, Action<int> changed, double minWidth = 200)
    {
        var combo = new ComboBox { MinWidth = minWidth };
        foreach (var label in labels)
            combo.Items.Add(label);
        combo.SelectedIndex = selected;
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedIndex >= 0)
                changed(combo.SelectedIndex);
        };
        return combo;
    }

    public static Button Button(string text, Action click, string? glyph = null, bool accent = false)
    {
        object content = text;
        if (glyph is not null)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            row.Children.Add(Icon(glyph, 14));
            row.Children.Add(new TextBlock { Text = text });
            content = row;
        }
        var button = new Button { Content = content };
        if (glyph is not null)
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, text); // the icon row has no name of its own
        if (accent)
            button.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
        button.Click += (_, _) => click();
        return button;
    }

    public static Button IconButton(string glyph, string tooltip, Action click, bool enabled = true)
    {
        var button = new Button
        {
            Content = Icon(glyph, 14),
            Width = 34,
            Height = 32,
            Padding = new Thickness(0),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            IsEnabled = enabled,
            // A disabled arrow (first/last item) disappears but keeps its place, so rows stay aligned.
            Opacity = enabled ? 1 : 0,
        };
        ToolTipService.SetToolTip(button, tooltip);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, tooltip);
        button.Click += (_, _) => click();
        return button;
    }

    public static StackPanel Row(params UIElement[] children)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        foreach (var child in children)
            row.Children.Add(child);
        return row;
    }

    public static StackPanel Column(double spacing, params UIElement[] children)
    {
        var column = new StackPanel { Spacing = spacing };
        foreach (var child in children)
            column.Children.Add(child);
        return column;
    }

    public static TextBox TextBox(string header, string? value, string? placeholder = null, bool ltr = false) => new()
    {
        Header = header,
        Text = value ?? "",
        PlaceholderText = placeholder ?? "",
        FlowDirection = ltr ? FlowDirection.LeftToRight : Strings.Flow,
    };

    /// <summary>
    /// A text box whose value is saved once typing pauses, on Enter and when the user leaves it, not on
    /// every key press. The pause matters: closing the window does not always move the focus first.
    /// </summary>
    public static TextBox CommitTextBox(string? value, string placeholder, Action<string> commit, double width = 320)
    {
        var box = new TextBox { Text = value ?? "", PlaceholderText = placeholder, Width = width, FlowDirection = FlowDirection.LeftToRight };
        string last = box.Text;
        void Commit()
        {
            if (box.Text != last)
            {
                last = box.Text;
                commit(box.Text);
            }
        }
        var pause = box.DispatcherQueue.CreateTimer();
        pause.Interval = TimeSpan.FromMilliseconds(800);
        pause.IsRepeating = false;
        pause.Tick += (_, _) => Commit();
        box.TextChanged += (_, _) => { pause.Stop(); pause.Start(); };
        box.LostFocus += (_, _) => { pause.Stop(); Commit(); };
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Enter) { pause.Stop(); Commit(); }
        };
        box.Unloaded += (_, _) => { pause.Stop(); Commit(); };
        return box;
    }

    /// <summary>Up / down / edit / delete buttons shown on every list item.</summary>
    public static StackPanel ListActions<T>(List<T> list, T item, Action changed, Action? edit, Action? delete)
    {
        int index = list.IndexOf(item);
        var row = Row(
            IconButton("", Strings.MoveUp, () => { Move(list, index, -1); changed(); }, index > 0),
            IconButton("", Strings.MoveDown, () => { Move(list, index, +1); changed(); }, index < list.Count - 1));
        row.Spacing = 0;
        if (edit is not null)
            row.Children.Add(IconButton("", Strings.Edit, edit));
        if (delete is not null)
            row.Children.Add(IconButton("", Strings.Delete, delete));
        return row;
    }

    private static void Move<T>(List<T> list, int index, int delta)
    {
        int target = index + delta;
        if (index < 0 || target < 0 || target >= list.Count)
            return;
        (list[index], list[target]) = (list[target], list[index]);
    }

    public static Border EmptyState(string text) => new()
    {
        Padding = new Thickness(16, 20, 16, 20),
        Style = Style("SwCard"),
        Child = new TextBlock
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            Style = Style("SwSecondaryText"),
        },
    };
}
