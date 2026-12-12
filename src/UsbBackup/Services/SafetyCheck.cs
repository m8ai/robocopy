using UsbBackup.Models;

namespace UsbBackup.Services;

public sealed class SafetyCheckResult
{
    public List<string> Errors { get; } = [];
    public List<string> Warnings { get; } = [];
    public int SourceFiles { get; set; }
    public long SourceBytes { get; set; }
    /// <summary>Nur bei /MIR: Dateien, die im Ziel gelöscht werden.</summary>
    public int FilesToDelete { get; set; }
    public bool IsOk => Errors.Count == 0;
}

/// <summary>Prüfungen vor dem Start – vor allem /MIR kann sonst das Backup löschen.</summary>
public static class SafetyCheck
{
    public const int DeleteWarningThreshold = 50;

    public static Task<SafetyCheckResult> RunAsync(BackupProfile profile, CancellationToken token)
        => Task.Run(() => Run(profile, token), token);

    private static SafetyCheckResult Run(BackupProfile profile, CancellationToken token)
    {
        var result = new SafetyCheckResult();
        var source = RobocopyCommand.NormalizePath(profile.Source);
        var target = RobocopyCommand.NormalizePath(profile.Target);

        if (string.IsNullOrWhiteSpace(source)) result.Errors.Add("Es ist keine Quelle angegeben.");
        if (string.IsNullOrWhiteSpace(target)) result.Errors.Add("Es ist kein Ziel angegeben.");
        if (!result.IsOk) return result;

        if (!Directory.Exists(source))
            result.Errors.Add($"Die Quelle {source} wurde nicht gefunden. Ist das Laufwerk angeschlossen?");

        var targetRoot = Path.GetPathRoot(Path.GetFullPath(target));
        if (!string.IsNullOrEmpty(targetRoot) && !Directory.Exists(targetRoot))
            result.Errors.Add($"Das Ziellaufwerk {targetRoot} ist nicht verbunden. Ist die externe Festplatte angeschlossen?");

        var fullSource = WithTrailingSeparator(source);
        var fullTarget = WithTrailingSeparator(target);
        if (string.Equals(fullSource, fullTarget, StringComparison.OrdinalIgnoreCase))
            result.Errors.Add("Quelle und Ziel sind identisch.");
        else if (fullTarget.StartsWith(fullSource, StringComparison.OrdinalIgnoreCase))
            result.Errors.Add("Das Ziel liegt innerhalb der Quelle – das würde sich selbst kopieren.");
        else if (fullSource.StartsWith(fullTarget, StringComparison.OrdinalIgnoreCase))
            result.Errors.Add("Die Quelle liegt innerhalb des Ziels.");

        if (!result.IsOk) return result;

        // Dateien zählen
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.System, // z.B. "System Volume Information", "$RECYCLE.BIN"
        };

        var sourceFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in new DirectoryInfo(source).EnumerateFiles("*", options))
        {
            token.ThrowIfCancellationRequested();
            sourceFiles.Add(Path.GetRelativePath(source, file.FullName));
            result.SourceBytes += file.Length;
        }
        result.SourceFiles = sourceFiles.Count;

        if (result.SourceFiles == 0)
        {
            if (profile.Mode == CopyMode.Mirror)
                result.Errors.Add("Die Quelle ist leer! Beim Spiegeln (/MIR) würde das komplette Ziel gelöscht.");
            else
                result.Warnings.Add("Die Quelle ist leer – es gibt nichts zu kopieren.");
            return result;
        }

        if (profile.Mode == CopyMode.Mirror && Directory.Exists(target))
        {
            foreach (var file in new DirectoryInfo(target).EnumerateFiles("*", options))
            {
                token.ThrowIfCancellationRequested();
                if (!sourceFiles.Contains(Path.GetRelativePath(target, file.FullName)))
                    result.FilesToDelete++;
            }

            if (result.FilesToDelete >= DeleteWarningThreshold)
                result.Warnings.Add($"Im Ziel werden {result.FilesToDelete:N0} Dateien GELÖSCHT, die es in der Quelle nicht mehr gibt.");
        }

        if (profile.Mode == CopyMode.Move)
            result.Warnings.Add("Modus „Verschieben“: Die Dateien werden nach dem Kopieren in der QUELLE gelöscht.");

        return result;
    }

    private static string WithTrailingSeparator(string path)
        => Path.GetFullPath(path).TrimEnd('\\', '/') + Path.DirectorySeparatorChar; // "F:\" bleibt "F:\"

    public static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1) { value /= 1024; unit++; }
        return $"{value:0.##} {units[unit]}";
    }
}
