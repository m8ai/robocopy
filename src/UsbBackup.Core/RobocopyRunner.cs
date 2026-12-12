using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace UsbBackup;

public static class RobocopyRunner
{
    public static string? CreateLogFile(string? logDirectory)
    {
        if (string.IsNullOrWhiteSpace(logDirectory))
            return null;
        var dir = Path.IsPathRooted(logDirectory)
            ? logDirectory
            : Path.Combine(AppContext.BaseDirectory, logDirectory);
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, $"backup_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.log");
    }

    public static List<string> BuildArguments(BackupJob job, string? logFile, bool listOnly, bool noProgress = false)
    {
        var args = new List<string> { TrimForRobocopy(job.Source), TrimForRobocopy(job.Target), "/MIR" };

        if (job.ExcludeHiddenAndSystem)
            args.Add("/XA:SH");

        args.Add($"/R:{job.Retries}");
        args.Add($"/W:{job.WaitSeconds}");

        if (listOnly)
            args.Add("/L");

        if (noProgress)
            args.Add("/NP");

        if (logFile is not null)
        {
            args.Add($"/UNILOG+:{logFile}");
            args.Add("/TEE");
        }

        args.AddRange(job.ExtraOptions);
        return args;
    }

    public static int Run(IEnumerable<string> arguments)
    {
        var psi = new ProcessStartInfo("robocopy") { UseShellExecute = false };
        foreach (var arg in arguments)
            psi.ArgumentList.Add(arg);

        using var process = Process.Start(psi)
                            ?? throw new InvalidOperationException("robocopy konnte nicht gestartet werden.");
        process.WaitForExit();
        return process.ExitCode;
    }

    /// <summary>
    /// Startet robocopy ohne eigenes Konsolenfenster und liefert jede Ausgabezeile an <paramref name="onLine"/>.
    /// Bei Abbruch über das Token wird robocopy beendet.
    /// </summary>
    public static async Task<int> RunAsync(IEnumerable<string> arguments, Action<string> onLine, CancellationToken cancellationToken)
    {
        // robocopy schreibt in der OEM-Codepage (z.B. 850), sonst werden Umlaute falsch dargestellt.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var encoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);

        var psi = new ProcessStartInfo("robocopy")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = encoding,
            StandardErrorEncoding = encoding,
        };
        foreach (var arg in arguments)
            psi.ArgumentList.Add(arg);

        using var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) onLine(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) onLine(e.Data); };

        if (!process.Start())
            throw new InvalidOperationException("robocopy konnte nicht gestartet werden.");
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            throw;
        }

        return process.ExitCode;
    }

    /// <summary>robocopy-Exitcodes: 0–7 = erfolgreich, ab 8 = Fehler.</summary>
    public static string DescribeExitCode(int code)
    {
        if (code >= 8)
        {
            var parts = new List<string>();
            if ((code & 8) != 0) parts.Add("einige Dateien/Ordner konnten nicht kopiert werden");
            if ((code & 16) != 0) parts.Add("schwerer Fehler (z.B. Zugriff verweigert, Laufwerk fehlt)");
            return "FEHLER: " + string.Join(", ", parts);
        }

        if (code == 0)
            return "Alles aktuell, nichts zu tun.";

        var info = new List<string>();
        if ((code & 1) != 0) info.Add("Dateien kopiert");
        if ((code & 2) != 0) info.Add("zusätzliche Dateien im Ziel entfernt");
        if ((code & 4) != 0) info.Add("abweichende Dateien gefunden");
        return "OK: " + string.Join(", ", info);
    }

    // Ein abschließender Backslash in einem Pfad mit Leerzeichen ("D:\Meine Fotos\")
    // wird beim Quoten zu \" und verwirrt robocopy. Laufwerkswurzeln (G:\) bleiben unverändert.
    private static string TrimForRobocopy(string path)
    {
        bool isDriveRoot = path.Length == 3 && path[1] == ':' && path[2] is '\\' or '/';
        return isDriveRoot ? path : path.TrimEnd('\\', '/');
    }
}
