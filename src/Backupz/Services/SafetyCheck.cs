using System.IO.Enumeration;
using Backupz.Models;

namespace Backupz.Services;

public sealed class SafetyCheckResult
{
    public List<string> Errors { get; } = [];
    public List<string> Warnings { get; } = [];
    /// <summary>true, wenn Dateien gezählt wurden (beim Spiegeln immer, sonst nur bei knappem Platz).</summary>
    public bool IsCounted { get; set; }
    public int SourceFiles { get; set; }
    public long SourceBytes { get; set; }
    /// <summary>Nur bei /MIR: Dateien, die im Ziel gelöscht werden.</summary>
    public int FilesToDelete { get; set; }
    /// <summary>Freier Platz im Ziel, null = nicht ermittelbar.</summary>
    public long? FreeBytes { get; set; }
    /// <summary>Zusätzlich benötigter Platz für neue und größer gewordene Dateien (nur wenn gezählt).</summary>
    public long RequiredBytes { get; set; }
    public bool IsOk => Errors.Count == 0;
}

/// <summary>Prüfungen vor dem Start – vor allem /MIR kann sonst das Backup löschen.</summary>
public static class SafetyCheck
{
    public const int DeleteWarningThreshold = 50;

    /// <param name="progress">Meldet die Anzahl bereits gelesener Dateien.</param>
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

        var filter = new ExclusionFilter(profile);
        foreach (var entry in filter.InvalidEntries)
            result.Errors.Add($"Ausschluss „{entry}“: Platzhalter (* und ?) sind nur in Namen erlaubt, nicht in Pfaden.");

        if (!result.IsOk) return result;

        result.FreeBytes = DiskSpace.Get(target)?.Free;

        if (profile.Mode == CopyMode.Mirror || NeedsSpaceScan(profile.Mode, source, target, result.FreeBytes))
        {
            Scan(result, profile.Mode, source, target, filter, progress, token);
            if (!result.IsOk) return result;
        }
        else if (!EnumerateFiles(source, filter).Any(f => !f.Skipped))
        {
            // Kein vollständiger Scan nötig – das spart bei großen Laufwerken viel Zeit.
            result.Warnings.Add("In der Quelle gibt es nichts zu kopieren (leer oder alles ausgeschlossen).");
        }

        if (profile.Mode == CopyMode.Move)
            result.Warnings.Add("Modus „Verschieben“: Die Dateien werden nach dem Kopieren in der QUELLE gelöscht.");

        return result;
    }

    /// <summary>
    /// Kopieren/Verschieben: Dateien nur zählen, wenn der Platz knapp werden könnte. Passt alles,
    /// was auf dem Quelllaufwerk liegt, in den freien Platz im Ziel, reicht er auf jeden Fall.
    /// </summary>
    private static bool NeedsSpaceScan(CopyMode mode, string source, string target, long? free)
    {
        if (free is null) return false;

        // Verschieben auf demselben Laufwerk: jede Datei gibt ihren Platz gleich wieder frei.
        if (mode == CopyMode.Move && string.Equals(Path.GetPathRoot(Path.GetFullPath(source)),
                Path.GetPathRoot(Path.GetFullPath(target)), StringComparison.OrdinalIgnoreCase))
            return false;

        return DiskSpace.Get(source) is not { } sourceSpace || sourceSpace.Used > free;
    }

    /// <summary>Liest Quelle und Ziel gleichzeitig ein (meist zwei verschiedene Laufwerke).</summary>
    private static void Scan(SafetyCheckResult result, CopyMode mode, string source, string target,
                             ExclusionFilter filter, IProgress<long>? progress, CancellationToken token)
    {
        long scanned = 0;
        Dictionary<string, (long Length, bool Skipped)> Read(string root)
        {
            var files = new Dictionary<string, (long, bool)>(StringComparer.OrdinalIgnoreCase);
            if (!Directory.Exists(root)) return files;
            foreach (var (relativePath, length, skipped) in EnumerateFiles(root, filter))
            {
                token.ThrowIfCancellationRequested();
                files[relativePath] = (length, skipped);
                long n = Interlocked.Increment(ref scanned);
                if (n % 2000 == 0) progress?.Report(n);
            }
            return files;
        }

        var sourceTask = Task.Run(() => Read(source), token);
        var targetTask = Task.Run(() => Read(target), token);
        var sourceFiles = sourceTask.GetAwaiter().GetResult();
        var targetFiles = targetTask.GetAwaiter().GetResult();

        long freedBytes = 0;
        foreach (var (path, file) in sourceFiles)
        {
            if (file.Skipped) continue; // /XA:SH: wird nicht kopiert, gilt aber als vorhanden
            result.SourceFiles++;
            result.SourceBytes += file.Length;

            long growth = file.Length - (targetFiles.TryGetValue(path, out var old) ? old.Length : 0);
            if (growth > 0) result.RequiredBytes += growth;
            else freedBytes -= growth;
        }
        result.IsCounted = true;

        if (result.SourceFiles == 0)
        {
            if (mode == CopyMode.Mirror)
                result.Errors.Add("In der Quelle gibt es keine Dateien (leer oder alles ausgeschlossen)! Beim Spiegeln (/MIR) könnte das Ziel gelöscht werden.");
            else
                result.Warnings.Add("In der Quelle gibt es nichts zu kopieren (leer oder alles ausgeschlossen).");
            return;
        }

        if (mode == CopyMode.Mirror)
        {
            foreach (var (path, file) in targetFiles)
            {
                if (sourceFiles.ContainsKey(path)) continue;
                result.FilesToDelete++;
                freedBytes += file.Length;
            }
            if (result.FilesToDelete >= DeleteWarningThreshold)
                result.Warnings.Add($"Im Ziel werden {result.FilesToDelete:N0} Dateien GELÖSCHT, die es in der Quelle nicht mehr gibt.");
        }

        if (SpaceWarning(result.RequiredBytes, freedBytes, result.FreeBytes) is { } warning)
            result.Warnings.Add(warning);
    }

    /// <summary>Warnung, wenn der freie Platz im Ziel nicht (sicher) reicht, sonst null.</summary>
    public static string? SpaceWarning(long required, long freed, long? free)
    {
        if (free is not { } available || required <= available) return null;

        var numbers = $"benötigt werden {FormatBytes(required)}, frei sind {FormatBytes(available)}";
        return required - freed <= available
            ? $"Der Platz im Ziel ist knapp: {numbers}. Er reicht nur, wenn robocopy alte Dateien im Ziel rechtzeitig löscht oder verkleinert."
            : $"Zu wenig Platz im Ziel: {numbers}. Das Backup würde unvollständig.";
    }

    private static readonly EnumerationOptions ScanOptions = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = 0, // Ausschlüsse regelt der ExclusionFilter
    };

    /// <summary>
    /// Liefert alle Dateien unterhalb von <paramref name="root"/> als (relativer Pfad, Größe, per /XA:SH ausgelassen).
    /// Über /XD und /XF ausgeschlossene Dateien fehlen ganz – robocopy löscht sie auch im Ziel nicht.
    /// Nutzt FileSystemEnumerable direkt – ohne FileInfo-Objekt pro Datei.
    /// </summary>
    private static IEnumerable<(string RelativePath, long Length, bool Skipped)> EnumerateFiles(string root, ExclusionFilter filter)
    {
        var fullRoot = Path.GetFullPath(root);
        int rootLength = fullRoot.TrimEnd('\\', '/').Length;

        return new FileSystemEnumerable<(string, long, bool)>(
            fullRoot,
            (ref FileSystemEntry entry) =>
            {
                var directory = entry.Directory;
                var relativeDirectory = directory.Length > rootLength ? directory[(rootLength + 1)..] : [];
                return (Path.Join(relativeDirectory, entry.FileName), entry.Length, filter.IsSkippedByAttribute(entry.Attributes));
            },
            ScanOptions)
        {
            ShouldIncludePredicate = (ref FileSystemEntry entry) => !entry.IsDirectory && !filter.IsFileExcluded(ref entry),
            ShouldRecursePredicate = (ref FileSystemEntry entry) =>
                // Windows-Kompatibilitätslinks wie "Anwendungsdaten" können im Kreis führen.
                (entry.Attributes & (FileAttributes.System | FileAttributes.ReparsePoint)) != (FileAttributes.System | FileAttributes.ReparsePoint)
                && !filter.IsFolderExcluded(ref entry),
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
