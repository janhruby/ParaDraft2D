using System.Diagnostics;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ParaDraft.App.Services;

namespace ParaDraft.App.ViewModels;

public sealed partial class AppUpdateViewModel : ObservableObject
{
    private readonly IStatusReporter _host;
    private readonly AppSettings _settings;
    private readonly IAppSettingsStore _settingsStore;
    private IAppUpdateService _updateService = NullAppUpdateService.Instance;
    private string? _availableUpdateVersion;
    private string? _availableReleaseUrl;

    internal AppUpdateViewModel(IStatusReporter host, AppSettings settings, IAppSettingsStore settingsStore)
    {
        _host = host;
        _settings = settings;
        _settingsStore = settingsStore;
        _checkForUpdatesOnStartup = settings.CheckForUpdatesOnStartup;
    }

    public string CurrentVersion => _updateService.CurrentVersion;
    public bool IsInstalled => _updateService.IsInstalled;
    public string RepositoryUrl => _updateService.RepositoryUrl;
    public string VersionDisplay => $"ParaDraft2D v{_updateService.CurrentVersion}";

    [ObservableProperty] private bool _checkForUpdatesOnStartup = true;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckForUpdatesCommand))]
    private bool _isCheckingForUpdates;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckForUpdatesCommand))]
    [NotifyCanExecuteChangedFor(nameof(ApplyBannerUpdateCommand))]
    private bool _isDownloadingUpdate;

    [ObservableProperty] private bool _isUpdateBannerVisible;
    [ObservableProperty] private string _updateBannerMessage = string.Empty;
    [ObservableProperty] private string _updateBannerActionText = "Update & Restart";

    partial void OnCheckForUpdatesOnStartupChanged(bool value)
    {
        _settings.CheckForUpdatesOnStartup = value;
        _settingsStore.Save(_settings);
    }

    public void AttachUpdateService(IAppUpdateService updateService)
    {
        _updateService = updateService ?? NullAppUpdateService.Instance;
        OnPropertyChanged(nameof(CurrentVersion));
        OnPropertyChanged(nameof(IsInstalled));
        OnPropertyChanged(nameof(RepositoryUrl));
        OnPropertyChanged(nameof(VersionDisplay));
    }

    private bool CanCheckForUpdates() => !IsCheckingForUpdates && !IsDownloadingUpdate;
    private bool CanApplyBannerUpdate() => !IsDownloadingUpdate;

    [RelayCommand(CanExecute = nameof(CanCheckForUpdates))]
    private async Task CheckForUpdatesAsync()
    {
        IsCheckingForUpdates = true;
        _host.SetStatus($"Checking for updates (current v{_updateService.CurrentVersion})...");
        try
        {
            AppUpdateCheckResult result = await _updateService.CheckForUpdatesAsync();
            switch (result.Status)
            {
                case AppUpdateStatus.NotInstalled:
                    _host.SetStatus(
                        $"ParaDraft2D v{_updateService.CurrentVersion} is running in uninstalled/development mode.");
                    break;

                case AppUpdateStatus.UpToDate:
                    _host.SetStatus($"ParaDraft2D v{_updateService.CurrentVersion} is up to date.");
                    break;

                case AppUpdateStatus.Error:
                    _host.SetStatus($"Update check failed: {result.ErrorMessage}");
                    break;

                case AppUpdateStatus.UpdateAvailable:
                    if (!string.IsNullOrWhiteSpace(result.TargetVersion))
                    {
                        ShowUpdateBanner(result.TargetVersion, result.ReleaseUrl);
                        _host.SetStatus($"ParaDraft2D v{result.TargetVersion} is available.");
                    }
                    break;
            }
        }
        finally
        {
            IsCheckingForUpdates = false;
        }
    }

    public async Task CheckForUpdatesInBackgroundAsync()
    {
        if (!CheckForUpdatesOnStartup || IsCheckingForUpdates || IsDownloadingUpdate)
        {
            return;
        }

        IsCheckingForUpdates = true;
        try
        {
            AppUpdateCheckResult result = await _updateService.CheckForUpdatesAsync();
            if (result.Status == AppUpdateStatus.UpdateAvailable &&
                !string.IsNullOrWhiteSpace(result.TargetVersion))
            {
                ShowUpdateBanner(result.TargetVersion, result.ReleaseUrl);
                _host.SetStatus($"Update available: ParaDraft2D v{result.TargetVersion}");
            }
        }
        catch
        {
            // Startup check should fail silently when offline or unreachable
        }
        finally
        {
            IsCheckingForUpdates = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanApplyBannerUpdate))]
    private async Task ApplyBannerUpdateAsync()
    {
        if (_updateService.IsInstalled)
        {
            await DownloadAndInstallUpdateAsync(_availableUpdateVersion);
            return;
        }

        OpenExternalUrl(_availableReleaseUrl ?? $"{_updateService.RepositoryUrl.TrimEnd('/')}/releases/latest");
    }

    [RelayCommand]
    private void DismissUpdateBanner() => IsUpdateBannerVisible = false;

    [RelayCommand]
    private void OpenReleasesPage() =>
        OpenExternalUrl($"{_updateService.RepositoryUrl.TrimEnd('/')}/releases");

    private void ShowUpdateBanner(string targetVersion, string? releaseUrl)
    {
        _availableUpdateVersion = targetVersion;
        _availableReleaseUrl = releaseUrl;
        UpdateBannerMessage = $"ParaDraft2D v{targetVersion} is available (current: v{_updateService.CurrentVersion}).";
        UpdateBannerActionText = _updateService.IsInstalled ? "Update & Restart" : "Download Release";
        IsUpdateBannerVisible = true;
    }

    private async Task DownloadAndInstallUpdateAsync(string? targetVersion)
    {
        IsDownloadingUpdate = true;
        UpdateBannerActionText = "Downloading...";
        _host.SetStatus($"Downloading ParaDraft2D v{targetVersion}...");
        try
        {
            await _updateService.DownloadAndApplyUpdateAsync(pct =>
                Dispatcher.UIThread.Post(() => UpdateBannerActionText = $"Downloading {pct}%..."));
        }
        catch (Exception ex)
        {
            UpdateBannerActionText = "Update & Restart";
            _host.SetStatus($"Update download/install failed: {ex.Message}");
        }
        finally
        {
            IsDownloadingUpdate = false;
        }
    }

    private void OpenExternalUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri)
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            _host.SetStatus($"Could not open release page: {ex.Message}");
        }
    }
}
