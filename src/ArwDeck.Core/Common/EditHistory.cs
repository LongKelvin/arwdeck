namespace ArwDeck.Core;

/// <summary>
/// Undo / redo of snapshots. Call <see cref="Push"/> with the state <i>before</i> every change (that also drops the redo
/// branch, as every editor does); <see cref="TryUndo"/> / <see cref="TryRedo"/> swap the current state for the recorded one.
/// </summary>
public sealed class EditHistory<T>(int limit = 100)
{
    readonly List<T> _undo = new();
    readonly Stack<T> _redo = new();

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    public void Push(T before)
    {
        _undo.Add(before);
        if (_undo.Count > limit) _undo.RemoveAt(0);
        _redo.Clear();
    }

    /// <param name="current">The state being left; it becomes the redo target.</param>
    public bool TryUndo(T current, out T previous)
    {
        if (_undo.Count == 0) { previous = default!; return false; }
        previous = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        _redo.Push(current);
        return true;
    }

    /// <param name="current">The state being left; it becomes the undo target.</param>
    public bool TryRedo(T current, out T next)
    {
        if (!_redo.TryPop(out next!)) return false;
        _undo.Add(current);
        return true;
    }

    public void Clear() { _undo.Clear(); _redo.Clear(); }
}
