using System.Text.Json;
using UsbBackup.Models;

namespace UsbBackup.Services;

/// <summary>Speichert die Profile als JSON unter %APPDATA%\UsbBackup\profiles.json.</summary>
public static class ProfileStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static List<BackupProfile> Load()
    {
        if (!File.Exists(AppPaths.ProfilesFile))
            return [CreateDefaultProfile()];

        var json = File.ReadAllText(AppPaths.ProfilesFile);
        return JsonSerializer.Deserialize<List<BackupProfile>>(json, Options) ?? [];
    }

    public static void Save(IEnumerable<BackupProfile> profiles)
    {
        Directory.CreateDirectory(AppPaths.DataFolder);
        var tempFile = AppPaths.ProfilesFile + ".tmp";
        File.WriteAllText(tempFile, JsonSerializer.Serialize(profiles.ToList(), Options));
        File.Move(tempFile, AppPaths.ProfilesFile, overwrite: true);
    }

    /// <summary>Entspricht dem alten Skript: robocopy F:\ G:\ /MIR /R:6 /W:10</summary>
    private static BackupProfile CreateDefaultProfile() => new()
    {
        Name = "Fotos",
        Source = @"F:\",
        Target = @"G:\",
        Mode = CopyMode.Mirror,
        Retries = 6,
        WaitSeconds = 10,
    };
}
