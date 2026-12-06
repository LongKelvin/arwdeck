using System.Windows.Input;

namespace SonyMediaManager.ViewModels;

/// <summary>A data-driven menu item (card picker, quick looks). <see cref="Separator"/> renders as a separator.</summary>
public sealed record MenuEntryViewModel(string Header, ICommand? Command = null, bool IsCheckable = false, bool IsChecked = false,
                                        bool IsEnabled = true, string? InputGesture = null)
{
    public object? Parameter { get; init; }
    /// <summary>Submenu entries (e.g. looks of one brand).</summary>
    public IReadOnlyList<MenuEntryViewModel>? Children { get; init; }
    public bool IsSeparator { get; private init; }
    public static MenuEntryViewModel Separator { get; } = new("") { IsSeparator = true };
}
