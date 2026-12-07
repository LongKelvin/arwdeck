using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ArwDeck.ViewModels;

/// <summary>One shot in a duplicate group: the suggestion, and whether the user wants it deleted (click toggles).</summary>
public sealed partial class CullShotViewModel : ObservableObject
{
    readonly Action _changed;

    public CullShotViewModel(MediaItemViewModel vm, ShotSuggestion s, Action changed)
    {
        Vm = vm; Suggestion = s; _changed = changed;
        _isMarked = s.SuggestedAction == SuggestedAction.Delete;
    }

    public MediaItemViewModel Vm { get; }
    public ShotSuggestion Suggestion { get; }
    public bool IsBest => Suggestion.IsRecommendedKeep;
    public string ScoreText => $"{Suggestion.Score * 100:0}";
    public string Details =>
        $"Sharpness {Suggestion.SharpnessScore:P0} · Exposure {Suggestion.ExposureScore:P0}" +
        (Suggestion.AestheticScore is { } a ? $" · Look {a:P0}" : "");

    [ObservableProperty] bool _isMarked;
    partial void OnIsMarkedChanged(bool value) => _changed();

    [RelayCommand] void Toggle() => IsMarked = !IsMarked;
}

public sealed partial class CullGroupViewModel(string title, IReadOnlyList<CullShotViewModel> shots) : ObservableObject
{
    public string Title { get; } = title;
    public IReadOnlyList<CullShotViewModel> Shots { get; } = shots;

    /// <summary>Back to the suggestion: keep the best, mark the rest.</summary>
    [RelayCommand] void Suggested() { foreach (var s in Shots) s.IsMarked = !s.IsBest; }
    [RelayCommand] void KeepAll() { foreach (var s in Shots) s.IsMarked = false; }
}

/// <summary>
/// Review of near-duplicate groups. Nothing is deleted here: the window returns the marked shots and the gallery runs its
/// usual delete (with its confirmation and the card database repair).
/// </summary>
public sealed partial class CullViewModel : ObservableObject
{
    public CullViewModel(IReadOnlyList<CullGroup> groups, IReadOnlyDictionary<MediaItem, MediaItemViewModel> vms, int analysed)
    {
        Groups = groups.Select(g => new CullGroupViewModel(
            $"{g.Shots.Count} similar shots · {g.Taken:MMM d, HH:mm:ss}",
            g.Shots.Select(s => new CullShotViewModel(vms[s.Item], s.Suggestion, Update)).ToList())).ToList();
        Summary = $"{Groups.Count} group(s) of near-duplicates among {analysed} photos. The suggested keeper of each group is marked Best; " +
                  "the others are marked for deletion. Click a photo to change its mark.";
        Update();
    }

    public IReadOnlyList<CullGroupViewModel> Groups { get; }
    public string Summary { get; }
    [ObservableProperty] string _markedText = "";
    [ObservableProperty] int _markedCount;

    /// <summary>Set when the user confirms; the window closes.</summary>
    public IReadOnlyList<MediaItemViewModel>? Result { get; private set; }
    public event Action? CloseRequested;

    IEnumerable<CullShotViewModel> Marked => Groups.SelectMany(g => g.Shots).Where(s => s.IsMarked);

    void Update()
    {
        var marked = Marked.ToList();
        MarkedCount = marked.Count;
        MarkedText = marked.Count == 0 ? "Nothing marked" : $"{marked.Count} marked · {ByteSize.Format(marked.Sum(m => m.Vm.Item.TotalBytes))}";
        DeleteMarkedCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanDelete))]
    void DeleteMarked()
    {
        Result = Marked.Select(m => m.Vm).ToList();
        CloseRequested?.Invoke();
    }
    bool CanDelete() => MarkedCount > 0;

    [RelayCommand] void MarkAllSuggested() { foreach (var g in Groups) g.SuggestedCommand.Execute(null); }
    [RelayCommand] void ClearMarks() { foreach (var g in Groups) g.KeepAllCommand.Execute(null); }
}
