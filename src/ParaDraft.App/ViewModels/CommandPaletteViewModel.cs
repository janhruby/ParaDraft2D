using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ParaDraft.App.ViewModels;

public sealed partial class CommandPaletteViewModel : ObservableObject
{
    private readonly List<CommandPaletteEntry> _allEntries = [];

    public ObservableCollection<CommandPaletteEntry> FilteredEntries { get; } = [];

    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private string _query = string.Empty;

    partial void OnQueryChanged(string value) => Filter();

    public void SetEntries(IEnumerable<CommandPaletteEntry> entries)
    {
        _allEntries.Clear();
        _allEntries.AddRange(entries);
        Filter();
    }

    public void Open()
    {
        Query = string.Empty;
        IsOpen = true;
        Filter();
    }

    [RelayCommand]
    public void Toggle()
    {
        if (IsOpen)
        {
            IsOpen = false;
        }
        else
        {
            Open();
        }
    }

    [RelayCommand]
    private void ExecuteEntry(CommandPaletteEntry? entry)
    {
        if (entry is null) return;
        IsOpen = false;
        entry.Execute();
    }

    private void Filter()
    {
        FilteredEntries.Clear();
        string q = Query.Trim();
        foreach (CommandPaletteEntry entry in _allEntries)
        {
            if (string.IsNullOrEmpty(q) ||
                entry.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                entry.Category.Contains(q, StringComparison.OrdinalIgnoreCase))
            {
                FilteredEntries.Add(entry);
            }
        }
    }
}
