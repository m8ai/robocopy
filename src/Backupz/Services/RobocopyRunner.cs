using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Backupz.Services;

public static class RobocopyRunner
{
    // robocopy schreibt in der OEM-Codepage (z.B. 850) – sonst werden Umlaute falsch angezeigt.
    private static readonly Encoding OutputEncoding = CreateOemEncoding();

    private static Encoding CreateOemEncoding()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
    }

    /// <summary>
    /// Startet robocopy ohne Konsolenfenster und liefert jede Ausgabezeile an <paramref name="onLine"/>.
    /// Bei Abbruch wird robocopy beendet.
    /// </summary>
    public static async Task<int> RunAsync(IEnumerable<string> arguments, Action<string> onLine, CancellationToken cancellationToken)
    {
        var psi = new ProcessStartInfo("robocopy.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = OutputEncoding,
            StandardErrorEncoding = OutputEncoding,
        };
        foreach (var arg in arguments)
            psi.ArgumentList.Add(arg);

        using var process = new Process { StartInfo = psi };
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) onLine(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) onLine(e.Data); };

        process.Start();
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

        // Sicherstellen, dass alle Ausgabezeilen gelesen sind.
        process.WaitForExit();
        return process.ExitCode;
    }
}
