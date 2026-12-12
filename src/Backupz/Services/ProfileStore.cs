using System.Text.Json;
using Backupz.Models;

namespace Backupz.Services;

/// <summary>
/// Speichert jedes Profil als eigene JSON-Datei unter %APPDATA%\backupz\profiles\ (z.B. "Fotos.json").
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

    /// <summary>Dateien, die diese Sitzung geladen oder geschrieben hat. Nur diese werden beim Speichern ggf. gelöscht.</summary>
    private static readonly HashSet<string> KnownFiles = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Lädt alle Profile. Nicht lesbare Dateien werden übersprungen und in <paramref name="errors"/> gemeldet.</summary>
    public static List<BackupProfile> Load(out List<string> errors)
    {
        errors = [];
        MigrateSingleFile(errors);

        if (!Directory.Exists(AppPaths.ProfilesFolder))
            return [CreateDefaultProfile()];

        var profiles = new List<BackupProfile>();
        foreach (var file in Directory.EnumerateFiles(AppPaths.ProfilesFolder, "*.json"))
        {
            try
            {
                var profile = JsonSerializer.Deserialize<BackupProfile>(File.ReadAllText(file), Options);
                if (profile is null) continue;
                profile.FileName = Path.GetFileName(file);
                KnownFiles.Add(profile.FileName);
                profiles.Add(profile);
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                errors.Add($"{Path.GetFileName(file)}: {ex.Message}");
            }
        }

        if (profiles.Count == 0 && errors.Count == 0)
            return [CreateDefaultProfile()];

        return profiles
            .OrderBy(p => p.Order)
            .ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public static void Save(IReadOnlyList<BackupProfile> profiles)
    {
        Directory.CreateDirectory(AppPaths.ProfilesFolder);
        var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < profiles.Count; i++)
        {
            var profile = profiles[i];
            profile.Order = i;
            var fileName = UniqueFileName(profile.Name, written);
            var path = Path.Combine(AppPaths.ProfilesFolder, fileName);

            var tempFile = path + ".tmp";
            File.WriteAllText(tempFile, JsonSerializer.Serialize(profile, Options));
            File.Move(tempFile, path, overwrite: true);

            written.Add(fileName);
            KnownFiles.Add(fileName);
            profile.FileName = fileName;
        }

        // Dateien gelöschter oder umbenannter Profile entfernen
        foreach (var stale in KnownFiles.Where(f => !written.Contains(f)).ToList())
        {
            File.Delete(Path.Combine(AppPaths.ProfilesFolder, stale));
            KnownFiles.Remove(stale);
        }
    }

    private static string UniqueFileName(string profileName, HashSet<string> used)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var baseName = string.Concat(profileName.Trim().Select(c => invalid.Contains(c) ? '_' : c)).TrimEnd('.', ' ');
        if (string.IsNullOrEmpty(baseName))
            baseName = "Profil";

        var fileName = baseName + ".json";
        for (int n = 2; used.Contains(fileName); n++)
            fileName = $"{baseName} ({n}).json";
        return fileName;
    }

    /// <summary>
    /// Vorgängerversionen speicherten alle Profile in %APPDATA%\backupz\profiles.json.
    /// Diese werden einmalig in einzelne Dateien übernommen; die alte Datei bleibt als .bak erhalten.
    /// </summary>
    private static void MigrateSingleFile(List<string> errors)
    {
        if (!File.Exists(AppPaths.LegacyProfilesFile) || Directory.Exists(AppPaths.ProfilesFolder))
            return;
        try
        {
            var profiles = JsonSerializer.Deserialize<List<BackupProfile>>(File.ReadAllText(AppPaths.LegacyProfilesFile), Options) ?? [];
            Save(profiles);
            File.Move(AppPaths.LegacyProfilesFile, AppPaths.LegacyProfilesFile + ".bak", overwrite: true);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            errors.Add($"profiles.json konnte nicht übernommen werden: {ex.Message}");
        }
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
