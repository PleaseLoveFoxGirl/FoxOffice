using System.Text.Json;

namespace FoxOffice.Core;

public sealed class OfficeSettings
{
    public bool DarkTheme { get; set; }
    public bool AutoSave { get; set; } = true;
    public int AutoSaveSeconds { get; set; } = 30;
    public List<string> RecentFiles { get; set; } = [];
    public static string DefaultDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "FoxOffice");
}
public static class OfficeSettingsStore
{
    private static string PathName => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FoxOffice", "settings.json");
    public static OfficeSettings Load()
    {
        try
        {
            if (!File.Exists(PathName)) return new OfficeSettings();
            using var stream = File.OpenRead(PathName); if (stream.Length > 1_000_000) return new OfficeSettings();
            var settings = JsonSerializer.Deserialize<OfficeSettings>(stream) ?? new OfficeSettings();
            settings.AutoSaveSeconds = Math.Clamp(settings.AutoSaveSeconds, 10, 600);
            settings.RecentFiles = settings.RecentFiles.Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).Take(12).ToList();
            return settings;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return new OfficeSettings(); }
    }
    public static void Save(OfficeSettings settings)
    {
        settings.AutoSaveSeconds = Math.Clamp(settings.AutoSaveSeconds, 10, 600);
        AtomicFiles.WriteAllText(PathName, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }), false);
    }
    public static void Touch(OfficeSettings settings, string path)
    {
        settings.RecentFiles.RemoveAll(x => string.Equals(x, path, StringComparison.OrdinalIgnoreCase));
        settings.RecentFiles.Insert(0, path); if (settings.RecentFiles.Count > 12) settings.RecentFiles.RemoveRange(12, settings.RecentFiles.Count - 12);
    }
}
