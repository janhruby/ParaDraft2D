namespace ParaDraft.App.Services;

public interface IFileDialogService
{
    Task<string?> OpenFileAsync(string title, string filterName, IReadOnlyList<string> patterns);

    Task<string?> SaveFileAsync(
        string title,
        string suggestedFileName,
        string defaultExtension,
        string filterName,
        IReadOnlyList<string> patterns);
}

public sealed class NullFileDialogService : IFileDialogService
{
    public static NullFileDialogService Instance { get; } = new();

    public Task<string?> OpenFileAsync(string title, string filterName, IReadOnlyList<string> patterns) =>
        Task.FromResult<string?>(null);

    public Task<string?> SaveFileAsync(
        string title,
        string suggestedFileName,
        string defaultExtension,
        string filterName,
        IReadOnlyList<string> patterns) =>
        Task.FromResult<string?>(null);
}
