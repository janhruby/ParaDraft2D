using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace ParaDraft.App.Services;

public sealed class AvaloniaFileDialogService(TopLevel topLevel) : IFileDialogService
{
    public async Task<string?> OpenFileAsync(string title, string filterName, IReadOnlyList<string> patterns)
    {
        IReadOnlyList<IStorageFile> files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(filterName) { Patterns = patterns }]
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public async Task<string?> SaveFileAsync(
        string title,
        string suggestedFileName,
        string defaultExtension,
        string filterName,
        IReadOnlyList<string> patterns)
    {
        IStorageFile? file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedFileName,
            DefaultExtension = defaultExtension,
            FileTypeChoices = [new FilePickerFileType(filterName) { Patterns = patterns }]
        });
        return file?.TryGetLocalPath();
    }
}
