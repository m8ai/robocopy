namespace UsbBackup;

/// <summary>Sicherheitsprüfungen vor einem /MIR-Lauf.</summary>
public static class JobValidator
{
    /// <summary>Gibt eine Fehlermeldung zurück oder null, wenn alles passt.</summary>
    public static string? Validate(BackupJob job)
    {
        if (string.IsNullOrWhiteSpace(job.Source) || string.IsNullOrWhiteSpace(job.Target))
            return "Quelle und Ziel müssen angegeben sein.";
        if (!Directory.Exists(job.Source))
            return $"Quelle {job.Source} nicht gefunden. Ist das Laufwerk angeschlossen?";
        if (!Directory.Exists(job.Target))
            return $"Ziel {job.Target} nicht gefunden. Ist die USB-Festplatte angeschlossen?";
        if (string.Equals(Path.GetFullPath(job.Source).TrimEnd('\\', '/'),
                          Path.GetFullPath(job.Target).TrimEnd('\\', '/'),
                          StringComparison.OrdinalIgnoreCase))
            return "Quelle und Ziel sind identisch.";
        if (!string.IsNullOrWhiteSpace(job.TargetMarkerFile)
            && !File.Exists(Path.Combine(job.Target, job.TargetMarkerFile)))
            return $"Markierungsdatei '{job.TargetMarkerFile}' fehlt im Ziel – ist das die richtige Festplatte?";
        return null;
    }

    public const string EmptySourceMessage =
        "Die Quelle ist leer! /MIR würde das komplette Backup löschen – Abbruch.";

    public static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1) { value /= 1024; unit++; }
        return $"{value:0.##} {units[unit]}";
    }
}
