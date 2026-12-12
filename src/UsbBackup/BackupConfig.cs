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
    };

    public static BackupConfig Load(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"Konfigurationsdatei nicht gefunden: {path}");

        var config = JsonSerializer.Deserialize<BackupConfig>(File.ReadAllText(path), JsonOptions)
                     ?? throw new InvalidDataException("Konfigurationsdatei ist leer.");

        if (config.Jobs.Count == 0)
            throw new InvalidDataException("In der Konfiguration ist kein Job eingetragen.");

        foreach (var job in config.Jobs)
        {
            if (string.IsNullOrWhiteSpace(job.Source) || string.IsNullOrWhiteSpace(job.Target))
                throw new InvalidDataException($"Job '{job.Name}': Source und Target müssen gesetzt sein.");
        }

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
}
