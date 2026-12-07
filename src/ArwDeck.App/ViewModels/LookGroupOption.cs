using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ArwDeck.ViewModels;

/// <summary>One entry of a look-group picker: "All looks" or a group. <see cref="Section"/> is the heading it is listed under.</summary>
public sealed record LookGroupOption(string Name, string Section, string? Key)
{
    public const string AllName = "All looks";
    public static LookGroupOption All { get; } = new(AllName, "", null);

    public bool IsAll => Key == null;

    /// <summary>"All looks", then the groups in display order: yours, default looks, brands.</summary>
    public static IReadOnlyList<LookGroupOption> From(IEnumerable<CubeLut> luts) =>
    [
        All,
        .. LutGroups.Of(luts).Select(g => new LookGroupOption(g.Name, g.Kind switch
        {
            LutKind.User => "My groups",
            LutKind.Default => "Default",
            _ => "Brands",
        }, g.Name)),
    ];
}

/// <summary>The "which group?" question when adding looks: type a name (new or existing) or pick one of yours.</summary>
public sealed partial class LookGroupPickerViewModel : ObservableObject
{
    public LookGroupPickerViewModel(IReadOnlyList<string> existing, string suggested)
    {
        Existing = [LutGroups.UserRootName, .. existing.Where(g => g != LutGroups.UserRootName)];
        _name = suggested == "" ? LutGroups.UserRootName : suggested;
    }

    public IReadOnlyList<string> Existing { get; }
    [ObservableProperty] string _name;

    [RelayCommand] void Pick(string group) => Name = group;

    /// <summary>The chosen group as the library wants it ("" = My looks).</summary>
    public string Result => LutGroups.CleanUserName(Name);
}
