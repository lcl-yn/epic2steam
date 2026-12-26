using System.Text.Json;
using System.Text.Json.Serialization;

namespace Epic2Steam;

/// <summary>
/// 工具配置。路径都可以在界面里改，保存后下次自动带出。
/// </summary>
internal sealed class AppConfig
{
    public string SteamDir { get; set; } = "";
    public string EpicLauncher { get; set; } = "";
    public string EpicDataDir { get; set; } = "";
    public string SteamUserId { get; set; } = "";
    public bool IncludeUninstalled { get; set; } = true;
    public bool DownloadArtwork { get; set; } = true;
    public bool PreferChineseTitles { get; set; } = true;
    public bool CreateEpicCollection { get; set; } = true;
    public bool RestartSteam { get; set; } = true;
    public bool MarkUninstalledDim { get; set; } = true;
    public bool AutoScrollLog { get; set; } = true;

    [JsonIgnore]
    public static string ConfigPath => Path.Combine(AppContext.BaseDirectory, "config.json");

    public static AppConfig LoadOrDetect()
    {
        AppConfig config;
        if (File.Exists(ConfigPath))
        {
            var json = File.ReadAllText(ConfigPath);
            config = JsonSerializer.Deserialize<AppConfig>(json) ?? new AppConfig();
            if (!json.Contains("CreateEpicCollection", StringComparison.Ordinal))
            {
                config.CreateEpicCollection = true;
            }

            if (!json.Contains("MarkUninstalledDim", StringComparison.Ordinal))
            {
                config.MarkUninstalledDim = true;
            }

            if (!json.Contains("AutoScrollLog", StringComparison.Ordinal))
            {
                config.AutoScrollLog = true;
            }
        }
        else
        {
            config = new AppConfig();
        }

        config.FillMissingFromDetection();
        return config;
    }

    public void FillMissingFromDetection()
    {
        if (string.IsNullOrWhiteSpace(SteamDir) || !Directory.Exists(SteamDir))
        {
            SteamDir = PathDetector.FindSteamDir() ?? SteamDir;
        }

        if (string.IsNullOrWhiteSpace(EpicLauncher) || !File.Exists(EpicLauncher))
        {
            EpicLauncher = PathDetector.FindEpicLauncher() ?? EpicLauncher;
        }

        if (string.IsNullOrWhiteSpace(EpicDataDir) || !Directory.Exists(EpicDataDir))
        {
            EpicDataDir = PathDetector.FindEpicDataDir() ?? EpicDataDir;
        }

        if (string.IsNullOrWhiteSpace(SteamUserId))
        {
            SteamUserId = PathDetector.FindPreferredSteamUserId(SteamDir) ?? "";
        }
    }

    public void Save()
    {
        var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(ConfigPath, json);
    }
}
