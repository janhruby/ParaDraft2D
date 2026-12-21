namespace ParaDraft.App.Services;

public enum AppUpdateStatus
{
    NotInstalled,
    UpToDate,
    UpdateAvailable,
    Error
}

public sealed record AppUpdateCheckResult(
    AppUpdateStatus Status,
    string? TargetVersion = null,
    string? ErrorMessage = null,
    string? ReleaseUrl = null);

public interface IAppUpdateService
{
    string CurrentVersion { get; }
    bool IsInstalled { get; }
    string RepositoryUrl { get; }
    Task<AppUpdateCheckResult> CheckForUpdatesAsync(CancellationToken cancellationToken = default);
    Task DownloadAndApplyUpdateAsync(Action<int>? progress = null, CancellationToken cancellationToken = default);
}

public sealed class NullAppUpdateService : IAppUpdateService
{
    public static NullAppUpdateService Instance { get; } = new();

    public string CurrentVersion { get; } =
        typeof(NullAppUpdateService).Assembly.GetName().Version?.ToString(3) ?? "0.1.0";

    public bool IsInstalled => false;
    public string RepositoryUrl => "https://github.com/janhruby/ParaDraft2D";

    public Task<AppUpdateCheckResult> CheckForUpdatesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new AppUpdateCheckResult(AppUpdateStatus.NotInstalled));

    public Task DownloadAndApplyUpdateAsync(Action<int>? progress = null, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}
