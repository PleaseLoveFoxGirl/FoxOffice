using System.Text.Json;

namespace FoxOffice.Core;

public sealed record ProtectedFontAsset(string FileName, string FullName, long Length, bool IsProtected, string Source);

/// <summary>
/// Read-only catalog of the complete font set already installed by the OS.
/// Proprietary Windows font binaries are not copied or redistributed; this API has no delete operation.
/// </summary>
public static class ProtectedFontCatalog
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase) { ".ttf", ".ttc", ".otf", ".otc", ".fon" };

    public static IReadOnlyList<ProtectedFontAsset> GetInstalled()
    {
        var directories = new List<string>();
        if (OperatingSystem.IsWindows()) directories.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts"));
        else
        {
            directories.Add("/usr/share/fonts"); directories.Add("/usr/local/share/fonts");
            directories.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".fonts"));
        }
        var result = new List<ProtectedFontAsset>();
        foreach (string directory in directories.Distinct(PathComparer))
        {
            if (!Directory.Exists(directory)) continue;
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(directory, "*", SearchOption.TopDirectoryOnly); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
            foreach (string path in files)
            {
                if (!Extensions.Contains(Path.GetExtension(path))) continue;
                try
                {
                    var info = new FileInfo(path);
                    if (!info.Exists || info.LinkTarget is not null) continue;
                    result.Add(new(info.Name, info.FullName, info.Length, true, OperatingSystem.IsWindows() ? "Windows 系统字体（只读引用）" : "系统字体（只读引用）"));
                    if (result.Count > 8192) throw new InvalidDataException("Font catalog exceeds 8192 files.");
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
        return result.OrderBy(x => x.FileName, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static string CreateManifest()
    {
        var fonts = GetInstalled();
        return JsonSerializer.Serialize(new
        {
            schema = "fox-font-catalog-1",
            platform = Environment.OSVersion.VersionString,
            policy = "系统字体只读引用；应用不提供删除操作；不再分发专有字体文件",
            count = fonts.Count,
            fonts
        }, new JsonSerializerOptions { WriteIndented = true });
    }

    private static IEqualityComparer<string> PathComparer => OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
}
