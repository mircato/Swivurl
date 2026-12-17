using System.ComponentModel;
using Microsoft.UI.Xaml.Media;
using Swivurl.Core.Models;

namespace Swivurl.App.Views;

/// <summary>One row of the picker. The icon arrives after the row is shown, so it notifies.</summary>
public sealed partial class BrowserItem(BrowserEntry entry, int index, bool suggested, string? detail) : INotifyPropertyChanged
{
    private static readonly PropertyChangedEventArgs IconChanged = new(nameof(Icon));
    private ImageSource? _icon;

    public event PropertyChangedEventHandler? PropertyChanged;

    public BrowserEntry Entry { get; } = entry;
    public string Name => Entry.Name;
    public string Hotkey { get; } = index < 9 ? (index + 1).ToString() : "";
    public bool HasHotkey => Hotkey.Length > 0;
    public bool IsSuggested { get; } = suggested;
    public string Detail { get; } = detail ?? "";
    public bool HasDetail => Detail.Length > 0;

    public ImageSource? Icon
    {
        get => _icon;
        set
        {
            if (ReferenceEquals(_icon, value))
                return;
            _icon = value;
            PropertyChanged?.Invoke(this, IconChanged);
        }
    }
}
