using Backupz.Models;

namespace Backupz.Services;

/// <summary>Baut die robocopy-Parameter aus einem Profil.</summary>
public static class RobocopyCommand
{
    public static List<string> BuildArguments(BackupProfile profile, bool dryRun, string? logFile)
    {
        var args = new List<string> { NormalizePath(profile.Source), NormalizePath(profile.Target) };

        switch (profile.Mode)
        {
            case CopyMode.Mirror: args.Add("/MIR"); break;
            case CopyMode.Copy: args.Add("/E"); break;
            case CopyMode.Move: args.Add("/E"); args.Add("/MOVE"); break;
        }

        args.Add($"/R:{profile.Retries}");
        args.Add($"/W:{profile.WaitSeconds}");

        if (profile.UseMultithreading)
            args.Add($"/MT:{profile.Threads}");

        args.AddRange(new ExclusionFilter(profile).ToArguments());

        // Keine Prozentanzeige pro Datei – die macht die Ausgabe im Fenster unlesbar.
        args.Add("/NP");

        if (dryRun)
            args.Add("/L");

        if (logFile is not null)
        {
            args.Add($"/UNILOG+:{logFile}");
            args.Add("/TEE");
        }

        return args;
    }

    public static string ToCommandLine(IEnumerable<string> arguments)
        => "robocopy " + string.Join(' ', arguments.Select(a => a.Contains(' ') ? $"\"{a}\"" : a));

    /// <summary>Logordner des Profils; leer = Standard, relative Pfade gelten ab dem Ordner der EXE.</summary>
    public static string GetLogFolder(BackupProfile profile)
    {
        var folder = profile.LogFolder.Trim();
        if (folder.Length == 0)
            return AppPaths.DefaultLogFolder;
        return Path.IsPathFullyQualified(folder) ? folder : Path.GetFullPath(Path.Combine(AppPaths.AppFolder, folder));
    }

    public static string CreateLogFileName(BackupProfile profile, DateTime time)
    {
        var safeName = string.Concat(profile.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        return Path.Combine(GetLogFolder(profile), $"{safeName}_{time:yyyy-MM-dd_HH-mm-ss}.log");
    }

    /// <summary>
    /// Entfernt einen abschließenden Backslash (außer bei Laufwerken wie G:\).
    /// Sonst wird aus "D:\Meine Fotos\" beim Quoten ein \" und robocopy liest den Pfad falsch.
    /// </summary>
    public static string NormalizePath(string path)
    {
        path = path.Trim();
        bool isDriveRoot = path.Length == 3 && path[1] == ':' && path[2] is '\\' or '/';
        if (path.Length == 2 && path[1] == ':')
            return path + "\\";
        return isDriveRoot ? path : path.TrimEnd('\\', '/');
    }

    /// <summary>robocopy-Exitcodes: 0–7 = erfolgreich, ab 8 = Fehler.</summary>
    public static (bool Success, string Text) DescribeExitCode(int code)
    {
        if (code >= 8)
        {
            var parts = new List<string>();
            if ((code & 8) != 0) parts.Add("einige Dateien konnten nicht kopiert werden");
            if ((code & 16) != 0) parts.Add("schwerer Fehler (z.B. Zugriff verweigert, Laufwerk fehlt)");
            return (false, "Fehler: " + string.Join(", ", parts));
        }

        if (code == 0)
            return (true, "Alles aktuell, nichts zu tun");

        var info = new List<string>();
        if ((code & 1) != 0) info.Add("Dateien kopiert");
        if ((code & 2) != 0) info.Add("zusätzliche Dateien im Ziel");
        if ((code & 4) != 0) info.Add("abweichende Dateien");
        return (true, "OK: " + string.Join(", ", info));
    }
}
