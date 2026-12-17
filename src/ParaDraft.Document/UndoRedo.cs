namespace ParaDraft.Document;

public interface IUndoableCommand
{
    string Description { get; }
    void Execute(CadDocument document);
    void Undo(CadDocument document);
}

public sealed class CompositeCommand(string description, IReadOnlyList<IUndoableCommand> commands) : IUndoableCommand
{
    public string Description { get; } = description;
    public IReadOnlyList<IUndoableCommand> Commands { get; } = commands;

    public void Execute(CadDocument document)
    {
        for (int i = 0; i < Commands.Count; i++)
        {
            Commands[i].Execute(document);
        }
    }

    public void Undo(CadDocument document)
    {
        for (int i = Commands.Count - 1; i >= 0; i--)
        {
            Commands[i].Undo(document);
        }
    }
}

public sealed class CommandHistory(CadDocument document, Action<CadDocument>? onMutated = null)
{
    private readonly Stack<IUndoableCommand> _undoStack = new();
    private readonly Stack<IUndoableCommand> _redoStack = new();
    private string? _activeTransactionDescription;
    private List<IUndoableCommand>? _activeTransactionCommands;

    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;
    public bool IsInTransaction => _activeTransactionCommands is not null;
    public IReadOnlyCollection<IUndoableCommand> UndoStack => _undoStack;
    public IReadOnlyCollection<IUndoableCommand> RedoStack => _redoStack;

    public void BeginTransaction(string description)
    {
        if (IsInTransaction)
        {
            throw new InvalidOperationException("A transaction is already active.");
        }
        _activeTransactionDescription = description;
        _activeTransactionCommands = [];
    }

    public void Execute(IUndoableCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (_activeTransactionCommands is not null)
        {
            command.Execute(document);
            _activeTransactionCommands.Add(command);
            return;
        }

        command.Execute(document);
        _undoStack.Push(command);
        _redoStack.Clear();
        onMutated?.Invoke(document);
    }

    public void Commit()
    {
        if (_activeTransactionCommands is null || _activeTransactionDescription is null)
        {
            throw new InvalidOperationException("No active transaction to commit.");
        }

        var commands = _activeTransactionCommands;
        string description = _activeTransactionDescription;
        _activeTransactionCommands = null;
        _activeTransactionDescription = null;

        if (commands.Count == 0)
        {
            return;
        }

        IUndoableCommand committed = commands.Count == 1
            ? commands[0]
            : new CompositeCommand(description, commands);

        _undoStack.Push(committed);
        _redoStack.Clear();
        onMutated?.Invoke(document);
    }

    public void Rollback()
    {
        if (_activeTransactionCommands is null)
        {
            throw new InvalidOperationException("No active transaction to roll back.");
        }

        var commands = _activeTransactionCommands;
        _activeTransactionCommands = null;
        _activeTransactionDescription = null;

        for (int i = commands.Count - 1; i >= 0; i--)
        {
            commands[i].Undo(document);
        }

        if (commands.Count > 0)
        {
            onMutated?.Invoke(document);
        }
    }

    public bool Undo()
    {
        if (IsInTransaction)
        {
            throw new InvalidOperationException("Cannot undo while a transaction is active.");
        }
        if (_undoStack.Count == 0)
        {
            return false;
        }

        IUndoableCommand cmd = _undoStack.Pop();
        cmd.Undo(document);
        _redoStack.Push(cmd);
        onMutated?.Invoke(document);
        return true;
    }

    public bool Redo()
    {
        if (IsInTransaction)
        {
            throw new InvalidOperationException("Cannot redo while a transaction is active.");
        }
        if (_redoStack.Count == 0)
        {
            return false;
        }

        IUndoableCommand cmd = _redoStack.Pop();
        cmd.Execute(document);
        _undoStack.Push(cmd);
        onMutated?.Invoke(document);
        return true;
    }

    public void Clear()
    {
        _undoStack.Clear();
        _redoStack.Clear();
        _activeTransactionCommands = null;
        _activeTransactionDescription = null;
    }
}
