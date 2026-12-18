namespace ERTextEditor.Core;

public sealed record EditAtom(
    string Archive,
    string FmgName,
    string IdKey,
    string? OldOverride,
    string? NewOverride,
    bool OldDeleted,
    bool NewDeleted);

public sealed record EditBatch(string Description, List<EditAtom> Changes);

public sealed class EditHistory
{
    private const int MaxDepth = 200;
    private readonly List<EditBatch> _undo = new();
    private readonly List<EditBatch> _redo = new();

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public string? NextUndoLabel => _undo.Count > 0 ? _undo[^1].Description : null;
    public string? NextRedoLabel => _redo.Count > 0 ? _redo[^1].Description : null;

    public void Push(EditBatch batch)
    {
        if (batch.Changes.Count == 0)
            return;
        _undo.Add(batch);
        if (_undo.Count > MaxDepth)
            _undo.RemoveAt(0);
        _redo.Clear();
    }

    public EditBatch? PopUndo()
    {
        if (_undo.Count == 0)
            return null;
        EditBatch b = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        _redo.Add(b);
        return b;
    }

    public EditBatch? PopRedo()
    {
        if (_redo.Count == 0)
            return null;
        EditBatch b = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        _undo.Add(b);
        return b;
    }

    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
    }
}
