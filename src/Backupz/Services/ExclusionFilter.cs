using System.IO.Enumeration;
using Backupz.Models;

namespace Backupz.Services;

/// <summary>
/// Ausschlüsse eines Profils. Liefert die robocopy-Parameter (/XA, /XD, /XF) und wendet
/// dieselben Regeln beim Einlesen in <see cref="SafetyCheck"/> an, damit beide zusammenpassen.
/// </summary>
public sealed class ExclusionFilter
{
    /// <summary>Windows-Systemordner auf jedem Laufwerk – nie sinnvoll zu sichern, oft „Zugriff verweigert“.</summary>
    private static readonly string[] SystemFolders = ["System Volume Information", "$RECYCLE.BIN"];

    private readonly bool _skipHiddenAndSystem;
    private readonly List<string> _folders;
    private readonly List<string> _files;
    private readonly string[] _folderPatterns, _folderPaths, _filePatterns, _filePaths;

    public ExclusionFilter(BackupProfile profile)
    {
        _skipHiddenAndSystem = profile.ExcludeHiddenAndSystem;
        _folders = [.. SystemFolders, .. Parse(profile.ExcludeFolders, profile)];
        _files = Parse(profile.ExcludeFiles, profile);

        (_folderPatterns, _folderPaths) = Split(_folders);
        (_filePatterns, _filePaths) = Split(_files);
    }

    /// <summary>Einträge wie „Bilder\*.tmp“: robocopy kennt Platzhalter nur in Namen, nicht in Pfaden.</summary>
    public IEnumerable<string> InvalidEntries => _folderPaths.Concat(_filePaths).Where(p => p.AsSpan().ContainsAny('*', '?'));

    public IEnumerable<string> ToArguments()
    {
        if (_skipHiddenAndSystem)
            yield return "/XA:SH";

        yield return "/XD";
        foreach (var folder in _folders) yield return folder;

        if (_files.Count == 0) yield break;
        yield return "/XF";
        foreach (var file in _files) yield return file;
    }

    public bool IsFolderExcluded(ref FileSystemEntry entry) => Matches(ref entry, _folderPatterns, _folderPaths);

    public bool IsFileExcluded(ref FileSystemEntry entry) => Matches(ref entry, _filePatterns, _filePaths);

    /// <summary>/XA:SH gilt nur für Dateien in der Quelle.</summary>
    public bool IsSkippedByAttribute(FileAttributes attributes)
        => _skipHiddenAndSystem && (attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0;

    private static bool Matches(ref FileSystemEntry entry, string[] patterns, string[] paths)
    {
        foreach (var pattern in patterns)
            if (FileSystemName.MatchesWin32Expression(pattern, entry.FileName, ignoreCase: true))
                return true;

        return paths.Length > 0 && paths.Contains(entry.ToFullPath(), StringComparer.OrdinalIgnoreCase);
    }

    private static (string[] Patterns, string[] Paths) Split(List<string> entries) =>
    (
        [.. entries.Where(e => !e.Contains(Path.DirectorySeparatorChar)).Select(FileSystemName.TranslateWin32Expression)],
        [.. entries.Where(e => e.Contains(Path.DirectorySeparatorChar))]
    );

    /// <summary>
    /// Zerlegt „a; b; c“. Namen bleiben, wie sie sind; relative Pfade gelten ab der Quelle.
    /// Pfade in der Quelle werden zusätzlich für das Ziel eingetragen, damit /MIR den
    /// ausgeschlossenen Ordner dort nicht löscht.
    /// </summary>
    private static List<string> Parse(string text, BackupProfile profile)
    {
        char separator = Path.DirectorySeparatorChar;
        var source = RobocopyCommand.NormalizePath(profile.Source);
        var target = RobocopyCommand.NormalizePath(profile.Target);
        var sourcePrefix = source.TrimEnd('\\', '/') + separator;
        var result = new List<string>();

        foreach (var part in text.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            // "/" wird zu "\": sonst würde robocopy einen Eintrag wie "/MOVE" als Parameter lesen.
            var entry = part.Replace("\"", "").Trim().Replace(Path.AltDirectorySeparatorChar, separator).TrimEnd('\\', '/');
            if (entry.Length == 0) continue;

            if (entry.Contains(separator) && !Path.IsPathFullyQualified(entry))
                entry = sourcePrefix + entry.TrimStart(separator);
            result.Add(entry);

            if (entry.StartsWith(sourcePrefix, StringComparison.OrdinalIgnoreCase) && target.Length > 0)
                result.Add(target.TrimEnd('\\', '/') + separator + entry[sourcePrefix.Length..]);
        }

        return result;
    }
}
