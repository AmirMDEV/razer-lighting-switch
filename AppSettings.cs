using System.Text.Json;

namespace RazerLightingSwitch;

internal sealed class AppSettings
{
    private readonly object _saveLock = new();

    public string LastMode { get; set; } = "white";
    public int ColorArgb { get; set; } = Color.White.ToArgb();
    public int Brightness { get; set; } = 100;
    public bool StartWithWindows { get; set; } = true;
    public bool LogoFollowsLighting { get; set; } = true;
    public List<LightingScheduleEntry> Schedules { get; set; } = [];

    internal Color BaseColor => Color.FromArgb(ColorArgb);

    internal static AppSettings Load()
    {
        try
        {
            if (File.Exists(AppPaths.SettingsPath))
            {
                var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(AppPaths.SettingsPath)) ?? new();
                settings.Normalize();
                return settings;
            }
        }
        catch (Exception ex) { AppPaths.Log($"Settings load failed: {ex.Message}"); }
        return new();
    }

    internal IReadOnlyList<LightingScheduleEntry> GetSchedulesSnapshot()
    {
        lock (_saveLock)
            return Schedules.Select(entry => entry.Clone()).ToArray();
    }

    internal void ReplaceSchedules(IEnumerable<LightingScheduleEntry> entries)
    {
        lock (_saveLock)
        {
            Schedules = entries
                .Select(entry => entry.CloneNormalized())
                .OrderBy(entry => entry.MinuteOfDay)
                .ToList();
            SaveLocked();
        }
    }

    internal void Save()
    {
        lock (_saveLock) SaveLocked();
    }

    private void SaveLocked()
    {
        try
        {
            Normalize();
            var temporaryPath = AppPaths.SettingsPath + ".tmp";
            File.WriteAllText(
                temporaryPath,
                JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temporaryPath, AppPaths.SettingsPath, true);
        }
        catch (Exception ex) { AppPaths.Log($"Settings save failed: {ex.Message}"); }
    }

    private void Normalize()
    {
        Brightness = Math.Clamp(Brightness, 0, 100);
        Schedules ??= [];
        Schedules = Schedules.Select(entry => entry.CloneNormalized()).ToList();
    }
}
