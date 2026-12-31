using System.Text.Json;
using Backupz.Models;

namespace Backupz.Services;

/// <summary>
/// Speichert alle Profile in "backupz-profiles.json" im Ordner der backupz.exe.
/// </summary>
public static class ProfileStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>
    /// Lädt die Profile. Gibt es neben der EXE noch keine Profildatei, werden Profile älterer
    /// Versionen aus %APPDATA% übernommen; sonst wird ein Standardprofil angelegt.
    /// </summary>
    public static List<BackupProfile> Load(out List<string> errors)
    {
        errors = [];

        if (File.Exists(AppPaths.ProfilesFile))
        {
            try
            {
                return ReadList(AppPaths.ProfilesFile);
            }
            catch (JsonException ex)
            {
                // Defekte Datei sichern, damit sie beim nächsten Speichern nicht verloren geht.
                var backup = $"{AppPaths.ProfilesFile}.defekt-{DateTime.Now:yyyy-MM-dd_HH-mm-ss}";
                File.Copy(AppPaths.ProfilesFile, backup, overwrite: true);
                errors.Add($"{Path.GetFileName(AppPaths.ProfilesFile)} ist beschädigt ({ex.Message}). " +
                           $"Die Datei wurde gesichert als {Path.GetFileName(backup)}.");
                return [];
            }
        }

        var imported = ImportFromAppData(errors);
        if (imported.Count == 0)
            return [CreateDefaultProfile()];

        try
        {
            Save(imported);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            errors.Add($"Profile wurden übernommen, aber {AppPaths.ProfilesFile} konnte nicht geschrieben werden: {ex.Message}");
        }
        return imported;
    }

    public static void Save(IEnumerable<BackupProfile> profiles)
    {
        var tempFile = AppPaths.ProfilesFile + ".tmp";
        File.WriteAllText(tempFile, JsonSerializer.Serialize(profiles.ToList(), Options));
        File.Move(tempFile, AppPaths.ProfilesFile, overwrite: true);
    }

    private static List<BackupProfile> ReadList(string path)
        => JsonSerializer.Deserialize<List<BackupProfile>>(File.ReadAllText(path), Options) ?? [];

    /// <summary>
    /// Übernimmt Profile älterer Versionen (sie bleiben dort unverändert liegen):
    /// Version 1.2: %APPDATA%\backupz\profiles\*.json (eine Datei pro Profil)
    /// Version 1.0/1.1: %APPDATA%\backupz\profiles.json bzw. %APPDATA%\UsbBackup\profiles.json
    /// </summary>
    private static List<BackupProfile> ImportFromAppData(List<string> errors)
    {
        try
        {
            if (Directory.Exists(AppPaths.LegacyProfilesFolder))
            {
                var profiles = new List<(int Order, BackupProfile Profile)>();
                foreach (var file in Directory.EnumerateFiles(AppPaths.LegacyProfilesFolder, "*.json"))
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(file));
                    int order = doc.RootElement.TryGetProperty("Order", out var o) && o.TryGetInt32(out var n) ? n : int.MaxValue;
                    if (doc.RootElement.Deserialize<BackupProfile>(Options) is { } profile)
                        profiles.Add((order, profile));
                }
                if (profiles.Count > 0)
                    return profiles.OrderBy(p => p.Order).Select(p => p.Profile).ToList();
            }

            foreach (var file in AppPaths.LegacyProfilesFiles)
            {
                if (File.Exists(file))
                    return ReadList(file);
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            errors.Add($"Profile der Vorgängerversion konnten nicht übernommen werden: {ex.Message}");
        }
        return [];
    }

    /// <summary>Entspricht dem alten Skript: robocopy F:\ G:\ /MIR /XA:SH /R:6 /W:10</summary>
    private static BackupProfile CreateDefaultProfile() => new()
    {
        Name = "Fotos",
        Source = @"F:\",
        Target = @"G:\",
        Mode = CopyMode.Mirror,
        Retries = 6,
        WaitSeconds = 10,
        ExcludeHiddenAndSystem = true,
    };
}
