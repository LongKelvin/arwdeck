namespace SonyMediaManager.ViewModels;

/// <summary>
/// Bridge between a multi-select ListBox and a view model. The view pushes the current selection in
/// (<see cref="Update"/>); the view model asks for selection changes (<see cref="Select"/>, <see cref="SelectAll"/>),
/// which the view applies in one batch. See <c>Behaviors.ListBoxSelection</c>.
/// </summary>
public sealed class SelectionModel<T> : ISelectionModel where T : class
{
    public IReadOnlyList<T> Items { get; private set; } = [];
    public int Count => Items.Count;
    public event Action? Changed;
    public event Action<IReadOnlyCollection<object>?>? SelectRequested;

    public void Select(IEnumerable<T> items) => SelectRequested?.Invoke(items.Cast<object>().ToList());
    public void SelectAll() => SelectRequested?.Invoke(null);
    public void Clear() => Select([]);

    public void Update(IEnumerable<object> selected)
    {
        Items = selected.OfType<T>().ToList();
        Changed?.Invoke();
    }
}

public interface ISelectionModel
{
    event Action<IReadOnlyCollection<object>?>? SelectRequested;
    void Update(IEnumerable<object> selected);
}
