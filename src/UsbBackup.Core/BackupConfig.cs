using System.Text.Json;

namespace UsbBackup;

public sealed class BackupConfig
{
    public string? LogDirectory { get; set; }
    public int DeleteWarningThreshold { get; set; } = 50;
    public List<BackupJob> Jobs { get; set; } = [];

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true,
    };

    public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, "backup.json");

    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOptions));

    /// <summary>Lädt die Datei oder liefert eine Standardkonfiguration, falls sie fehlt.</summary>
    public static BackupConfig LoadOrDefault(string path)
        => File.Exists(path) ? Load(path, requireJobs: false) : CreateDefault();

    public static BackupConfig CreateDefault() => new()
    {
        LogDirectory = "logs",
        Jobs = [new BackupJob { Name = "Fotos", Source = @"F:\", Target = @"G:\" }],
    };

    public static BackupConfig Load(string path, bool requireJobs = true)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"Konfigurationsdatei nicht gefunden: {path}");

        var config = JsonSerializer.Deserialize<BackupConfig>(File.ReadAllText(path), JsonOptions)
                     ?? throw new InvalidDataException("Konfigurationsdatei ist leer.");

        if (requireJobs && config.Jobs.Count == 0)
            throw new InvalidDataException("In der Konfiguration ist kein Job eingetragen.");

        return config;
    }
}

public sealed class BackupJob
{
    public string Name { get; set; } = "Backup";
    public string Source { get; set; } = "";
    public string Target { get; set; } = "";
    public string? TargetMarkerFile { get; set; }
    public int Retries { get; set; } = 6;
    public int WaitSeconds { get; set; } = 10;
    public bool ExcludeHiddenAndSystem { get; set; } = true;
    public List<string> ExtraOptions { get; set; } = [];

    public override string ToString() => $"{Name}  ({Source} → {Target})";
}
