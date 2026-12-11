using System.Text.Json;
using System.Text.Json.Serialization;

namespace NetWatch;

internal sealed class Settings
{
    public int IntervalSeconds { get; set; } = 30;
    public List<string> PingTargets { get; set; } = new() { "1.1.1.1", "8.8.8.8" };
    public string HttpProbeUrl { get; set; } = "http://connectivitycheck.gstatic.com/generate_204";
    public bool StartMinimized { get; set; } = true;
    public bool StartWithWindows { get; set; }
    public bool NotifyOnStatusChange { get; set; } = true;
    public int GeoCacheMinutes { get; set; } = 15;
    public int RetentionDays { get; set; } = 14;
    public int HistoryPoints { get; set; } = 120;

    [JsonIgnore]
    public bool LoadedFromDisk { get; private set; }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    public static Settings Load()
    {
        try
        {
            if (File.Exists(AppPaths.SettingsFile))
            {
                var json = File.ReadAllText(AppPaths.SettingsFile);
                var settings = JsonSerializer.Deserialize<Settings>(json, JsonOptions) ?? new Settings();
                settings.LoadedFromDisk = true;
                settings.Normalize();
                return settings;
            }
        }
        catch
        {
            // Corrupt settings should never prevent monitoring from starting.
        }

        var fallback = new Settings();
        fallback.Normalize();
        return fallback;
    }

    public void Normalize()
    {
        IntervalSeconds = Math.Clamp(IntervalSeconds, 10, 3600);
        HistoryPoints = Math.Clamp(HistoryPoints, 20, 600);
        GeoCacheMinutes = Math.Clamp(GeoCacheMinutes, 1, 240);
        RetentionDays = Math.Clamp(RetentionDays, 1, 365);

        if (PingTargets == null || PingTargets.Count == 0)
            PingTargets = new List<string> { "1.1.1.1", "8.8.8.8" };

        if (string.IsNullOrWhiteSpace(HttpProbeUrl))
            HttpProbeUrl = "http://connectivitycheck.gstatic.com/generate_204";
    }

    public void Save()
    {
        try
        {
            AppPaths.EnsureInitialized();
            var json = JsonSerializer.Serialize(this, JsonOptions);
            var tmp = AppPaths.SettingsFile + ".tmp";
            File.WriteAllText(tmp, json);
            File.Move(tmp, AppPaths.SettingsFile, overwrite: true);
        }
        catch
        {
            // Settings are best-effort; monitoring continues either way.
        }
    }
}
