namespace UsbBackup;

/// <summary>
/// Vergleicht Quelle und Ziel, bevor robocopy /MIR läuft.
/// Unabhängig von der Sprache der robocopy-Ausgabe.
/// </summary>
public sealed record MirrorPreview(int SourceFiles, int NewOrChanged, int ToDelete, long BytesToCopy)
{
    public static MirrorPreview Create(BackupJob job)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = job.ExcludeHiddenAndSystem
                ? FileAttributes.Hidden | FileAttributes.System
                : 0,
        };

        var source = Index(job.Source, options);
        var target = Index(job.Target, options);

        int newOrChanged = 0;
        long bytes = 0;
        foreach (var (rel, src) in source)
        {
            if (!target.TryGetValue(rel, out var dst)
                || dst.Length != src.Length
                || Math.Abs((dst.LastWriteTimeUtc - src.LastWriteTimeUtc).TotalSeconds) > 2)
            {
                newOrChanged++;
                bytes += src.Length;
            }
        }

        int toDelete = target.Keys.Count(rel => !source.ContainsKey(rel));
        return new MirrorPreview(source.Count, newOrChanged, toDelete, bytes);
    }

    private static Dictionary<string, FileInfo> Index(string root, EnumerationOptions options)
    {
        var dir = new DirectoryInfo(root);
        var result = new Dictionary<string, FileInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in dir.EnumerateFiles("*", options))
            result[Path.GetRelativePath(dir.FullName, file.FullName)] = file;
        return result;
    }
}
