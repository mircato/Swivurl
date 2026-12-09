using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml.Media;
using Swivurl.Core.Models;

namespace Swivurl.App.Views;

public sealed partial class BrowserItem(BrowserEntry entry, int index, bool suggested, string? detail) : ObservableObject
{
    public BrowserEntry Entry { get; } = entry;
    public string Name => Entry.Name;
    public string Hotkey { get; } = index < 9 ? (index + 1).ToString() : "";
    public bool HasHotkey => Hotkey.Length > 0;
    public bool IsSuggested { get; } = suggested;
    public string Detail { get; } = detail ?? "";
    public bool HasDetail => Detail.Length > 0;

    [ObservableProperty]
    public partial ImageSource? Icon { get; set; }
}
