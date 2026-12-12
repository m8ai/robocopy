using UsbBackup;

// Aufruf:  UsbBackup.exe [--config pfad.json] [--dry-run] [--yes] [--no-pause]
//   --dry-run   nur anzeigen, was robocopy tun würde (robocopy /L)
//   --yes       keine Rückfragen (z.B. für die Aufgabenplanung)
//   --no-pause  am Ende nicht auf Tastendruck warten

var configPath = BackupConfig.DefaultPath;
bool dryRun = false, assumeYes = false, pause = true;

for (int i = 0; i < args.Length; i++)
{
    switch (args[i].ToLowerInvariant())
    {
        case "--config" when i + 1 < args.Length: configPath = args[++i]; break;
        case "--dry-run": dryRun = true; break;
        case "--yes" or "-y": assumeYes = true; pause = false; break;
        case "--no-pause": pause = false; break;
        default:
            Console.Error.WriteLine($"Unbekannter Parameter: {args[i]}");
            return 2;
    }
}

int exitCode;
try
{
    exitCode = RunAll();
}
catch (Exception ex)
{
    WriteColored($"Fehler: {ex.Message}", ConsoleColor.Red);
    exitCode = 1;
}

if (pause)
{
    Console.WriteLine();
    Console.WriteLine("Taste drücken zum Beenden ...");
    Console.ReadKey(intercept: true);
}
return exitCode;

int RunAll()
{
    if (!OperatingSystem.IsWindows())
        throw new PlatformNotSupportedException("robocopy gibt es nur unter Windows.");

    var config = BackupConfig.Load(configPath);
    var logFile = RobocopyRunner.CreateLogFile(config.LogDirectory);
    int worst = 0;

    foreach (var job in config.Jobs)
    {
        Console.WriteLine();
        WriteColored($"=== {job.Name}: {job.Source}  ->  {job.Target} ===", ConsoleColor.Cyan);

        int code = RunJob(job, config, logFile);
        worst = Math.Max(worst, code);
    }

    if (logFile is not null)
        Console.WriteLine($"\nLog: {logFile}");

    return worst;
}

int RunJob(BackupJob job, BackupConfig config, string? logFile)
{
    // 1. Sicherheitsprüfungen – bei /MIR ist ein falsches oder leeres Laufwerk gefährlich.
    if (JobValidator.Validate(job) is { } error)
        return Fail(error);

    // 2. Vorschau
    Console.WriteLine("Vergleiche Quelle und Ziel ...");
    var preview = MirrorPreview.Create(job);
    Console.WriteLine($"  Dateien in Quelle:        {preview.SourceFiles:N0}");
    Console.WriteLine($"  Neu/geändert (kopieren):  {preview.NewOrChanged:N0}  ({JobValidator.FormatBytes(preview.BytesToCopy)})");
    Console.WriteLine($"  Im Ziel zu löschen:       {preview.ToDelete:N0}");

    if (preview.SourceFiles == 0)
        return Fail(JobValidator.EmptySourceMessage);

    if (preview.ToDelete >= config.DeleteWarningThreshold && !dryRun)
    {
        WriteColored($"Achtung: {preview.ToDelete:N0} Dateien würden auf {job.Target} gelöscht.", ConsoleColor.Yellow);
        if (assumeYes)
            return Fail("Abbruch, da ohne Rückfrage (--yes) nicht so viel gelöscht wird. Erst manuell prüfen.");
        if (!Confirm("Trotzdem fortfahren?"))
            return Fail("Vom Benutzer abgebrochen.");
    }

    if (preview.NewOrChanged == 0 && preview.ToDelete == 0)
    {
        WriteColored("Backup ist bereits aktuell.", ConsoleColor.Green);
        return 0;
    }

    if (!dryRun && !assumeYes && !Confirm("Backup jetzt starten?"))
        return Fail("Vom Benutzer abgebrochen.");

    // 3. robocopy ausführen
    var arguments = RobocopyRunner.BuildArguments(job, logFile, listOnly: dryRun);
    Console.WriteLine($"robocopy {string.Join(' ', arguments)}");
    int code = RobocopyRunner.Run(arguments);

    WriteColored($"robocopy Exitcode {code}: {RobocopyRunner.DescribeExitCode(code)}",
                 code >= 8 ? ConsoleColor.Red : ConsoleColor.Green);
    return code >= 8 ? code : 0;
}

bool Confirm(string question)
{
    Console.Write($"{question} [j/N] ");
    var answer = Console.ReadLine()?.Trim().ToLowerInvariant();
    return answer is "j" or "ja" or "y" or "yes";
}

int Fail(string message)
{
    WriteColored(message, ConsoleColor.Red);
    return 16;
}

static void WriteColored(string text, ConsoleColor color)
{
    var old = Console.ForegroundColor;
    Console.ForegroundColor = color;
    Console.WriteLine(text);
    Console.ForegroundColor = old;
}
