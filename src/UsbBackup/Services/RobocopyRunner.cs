using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace UsbBackup.Services;

public static class RobocopyRunner
{
    /// <summary>
    /// Startet robocopy ohne Konsolenfenster und liefert jede Ausgabezeile an <paramref name="onLine"/>.
    /// Bei Abbruch wird robocopy beendet.
    /// </summary>
    public static async Task<int> RunAsync(IEnumerable<string> arguments, Action<string> onLine, CancellationToken cancellationToken)
    {
        // robocopy schreibt in der OEM-Codepage (z.B. 850) – sonst werden Umlaute falsch angezeigt.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var encoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);

        var psi = new ProcessStartInfo("robocopy.exe")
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
