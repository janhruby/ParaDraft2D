using System.Text.Json;
using System.Text.Json.Serialization;
using ParaDraft.Core;

namespace ParaDraft.App.Services;

public sealed class AppSettings
{
    public List<string> RecentFiles { get; set; } = [];
    public double GridMajorStepMm { get; set; } = 10.0;
    public int GridSubdivisions { get; set; } = 5;
    public bool SnapEnabled { get; set; } = true;
    public bool PrintLineweights { get; set; }
    public DisplayUnit DefaultUnit { get; set; } = DisplayUnit.Millimeters;
    public bool CheckForUpdatesOnStartup { get; set; } = true;
}

public interface IAppSettingsStore
{
    AppSettings Load();
    void Save(AppSettings settings);
}

public sealed class FileAppSettingsStore : IAppSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    public static FileAppSettingsStore Instance { get; } = new();

    public static string GetSettingsFilePath()
    {
        string baseDir;
        if (OperatingSystem.IsWindows())
        {
            baseDir = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        }
        else if (OperatingSystem.IsMacOS())
        {
            baseDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Library",
                "Application Support");
        }
        else
        {
            string? xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            baseDir = !string.IsNullOrWhiteSpace(xdg)
                ? xdg
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
        }

        return Path.Combine(baseDir, "ParaDraft2D", "settings.json");
    }

    public AppSettings Load()
    {
        try
        {
            string path = GetSettingsFilePath();
            if (!File.Exists(path))
            {
                return new AppSettings();
            }
            string json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        try
        {
            string path = GetSettingsFilePath();
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
            string json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(path, json);
        }
        catch
        {
            // Ignore IO errors in restricted/headless environments
        }
    }
}

public static class AppSettingsService
{
    public static string GetSettingsFilePath() => FileAppSettingsStore.GetSettingsFilePath();
    public static AppSettings Load() => FileAppSettingsStore.Instance.Load();
    public static void Save(AppSettings settings) => FileAppSettingsStore.Instance.Save(settings);
}
