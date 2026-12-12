using System.IO.Enumeration;
using Backupz.Models;

namespace Backupz.Services;

public sealed class SafetyCheckResult
{
    public List<string> Errors { get; } = [];
    public List<string> Warnings { get; } = [];
    /// <summary>true, wenn Dateien gezählt wurden (nur beim Spiegeln).</summary>
    public bool IsCounted { get; set; }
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

    /// <param name="progress">Meldet beim Spiegeln die Anzahl bereits gelesener Dateien.</param>
    public static Task<SafetyCheckResult> RunAsync(BackupProfile profile, IProgress<long>? progress, CancellationToken token)
        => Task.Run(() => Run(profile, progress, token), token);

    private static SafetyCheckResult Run(BackupProfile profile, IProgress<long>? progress, CancellationToken token)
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

        if (profile.Mode != CopyMode.Mirror)
        {
            // Kopieren/Verschieben löschen im Ziel nichts: es reicht zu wissen, dass die Quelle
            // nicht leer ist. Kein vollständiger Scan nötig – das spart bei großen Laufwerken viel Zeit.
            if (!EnumerateFiles(source).Any())
                result.Warnings.Add("Die Quelle ist leer – es gibt nichts zu kopieren.");
        }
        else
        {
            // Spiegeln: Quelle und Ziel gleichzeitig einlesen (meist zwei verschiedene Laufwerke).
            long scanned = 0;
            void Count()
            {
                long n = Interlocked.Increment(ref scanned);
                if (n % 2000 == 0) progress?.Report(n);
            }

            var sourceTask = Task.Run(() =>
            {
                var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                long bytes = 0;
                foreach (var (relativePath, length) in EnumerateFiles(source))
                {
                    token.ThrowIfCancellationRequested();
                    files.Add(relativePath);
                    bytes += length;
                    Count();
                }
                return (files, bytes);
            }, token);

            var targetTask = Task.Run(() =>
            {
                var files = new List<string>();
                if (!Directory.Exists(target)) return files;
                foreach (var (relativePath, _) in EnumerateFiles(target))
                {
                    token.ThrowIfCancellationRequested();
                    files.Add(relativePath);
                    Count();
                }
                return files;
            }, token);

            var (sourceFiles, sourceBytes) = sourceTask.GetAwaiter().GetResult();
            var targetFiles = targetTask.GetAwaiter().GetResult();

            result.IsCounted = true;
            result.SourceFiles = sourceFiles.Count;
            result.SourceBytes = sourceBytes;

            if (result.SourceFiles == 0)
            {
                result.Errors.Add("Die Quelle ist leer! Beim Spiegeln (/MIR) würde das komplette Ziel gelöscht.");
                return result;
            }

            result.FilesToDelete = targetFiles.Count(f => !sourceFiles.Contains(f));
            if (result.FilesToDelete >= DeleteWarningThreshold)
                result.Warnings.Add($"Im Ziel werden {result.FilesToDelete:N0} Dateien GELÖSCHT, die es in der Quelle nicht mehr gibt.");
        }

        if (profile.Mode == CopyMode.Move)
            result.Warnings.Add("Modus „Verschieben“: Die Dateien werden nach dem Kopieren in der QUELLE gelöscht.");

        return result;
    }

    private static readonly EnumerationOptions ScanOptions = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.System, // z.B. "System Volume Information", "$RECYCLE.BIN"
    };

    /// <summary>
    /// Liefert alle Dateien unterhalb von <paramref name="root"/> als (relativer Pfad, Größe).
    /// Nutzt FileSystemEnumerable direkt – ohne FileInfo-Objekt pro Datei.
    /// </summary>
    private static IEnumerable<(string RelativePath, long Length)> EnumerateFiles(string root)
    {
        var fullRoot = Path.GetFullPath(root);
        int rootLength = fullRoot.TrimEnd('\\', '/').Length;

        return new FileSystemEnumerable<(string, long)>(
            fullRoot,
            (ref FileSystemEntry entry) =>
            {
                var directory = entry.Directory;
                var relativeDirectory = directory.Length > rootLength ? directory[(rootLength + 1)..] : [];
                return (Path.Join(relativeDirectory, entry.FileName), entry.Length);
            },
            ScanOptions)
        {
            ShouldIncludePredicate = (ref FileSystemEntry entry) => !entry.IsDirectory,
        };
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
