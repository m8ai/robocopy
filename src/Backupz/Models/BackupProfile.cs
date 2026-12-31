using System.Text.Json.Serialization;
using Backupz.Infrastructure;

namespace Backupz.Models;

public enum CopyMode
{
    /// <summary>/MIR – Ziel wird exakt wie die Quelle (löscht im Ziel).</summary>
    Mirror,
    /// <summary>/E – kopiert alles inkl. Unterordner, löscht nichts.</summary>
    Copy,
    /// <summary>/E /MOVE – kopiert und löscht danach in der Quelle.</summary>
    Move,
}

/// <summary>Ein gespeichertes Backup-Profil.</summary>
public sealed class BackupProfile : ObservableObject
{
    private string _name = "Neues Profil";
    private string _source = "";
    private string _target = "";
    private CopyMode _mode = CopyMode.Mirror;
    private int _retries = 3;
    private int _waitSeconds = 10;
    private bool _useMultithreading;
    private int _threads = 8;
    private bool _excludeHiddenAndSystem;
    private string _excludeFolders = "";
    private string _excludeFiles = "";
    private bool _writeLog = true;
    private string _logFolder = "";
    private DateTime? _lastRun;
    private string? _lastResult;

    public string Name { get => _name; set => SetProperty(ref _name, value); }
    public string Source { get => _source; set => SetProperty(ref _source, value); }
    public string Target { get => _target; set => SetProperty(ref _target, value); }

    [JsonConverter(typeof(JsonStringEnumConverter<CopyMode>))]
    public CopyMode Mode { get => _mode; set => SetProperty(ref _mode, value); }

    /// <summary>/R:n – Anzahl Wiederholungen bei Fehlern.</summary>
    public int Retries { get => _retries; set => SetProperty(ref _retries, Math.Clamp(value, 0, 1_000_000)); }

    /// <summary>/W:n – Wartezeit zwischen Wiederholungen in Sekunden.</summary>
    public int WaitSeconds { get => _waitSeconds; set => SetProperty(ref _waitSeconds, Math.Clamp(value, 0, 3600)); }

    /// <summary>/MT:n – Multithreading.</summary>
    public bool UseMultithreading { get => _useMultithreading; set => SetProperty(ref _useMultithreading, value); }
    public int Threads { get => _threads; set => SetProperty(ref _threads, Math.Clamp(value, 1, 128)); }

    /// <summary>/XA:SH – versteckte und Systemdateien auslassen.</summary>
    public bool ExcludeHiddenAndSystem { get => _excludeHiddenAndSystem; set => SetProperty(ref _excludeHiddenAndSystem, value); }

    /// <summary>/XD – Ordner auslassen, mit Semikolon getrennt.</summary>
    public string ExcludeFolders { get => _excludeFolders; set => SetProperty(ref _excludeFolders, value ?? ""); }

    /// <summary>/XF – Dateien oder Muster auslassen, mit Semikolon getrennt.</summary>
    public string ExcludeFiles { get => _excludeFiles; set => SetProperty(ref _excludeFiles, value ?? ""); }

    /// <summary>/UNILOG+ – Logdatei schreiben.</summary>
    public bool WriteLog { get => _writeLog; set => SetProperty(ref _writeLog, value); }

    /// <summary>Ordner für Logdateien, leer = Standardordner.</summary>
    public string LogFolder { get => _logFolder; set => SetProperty(ref _logFolder, value); }

    public DateTime? LastRun { get => _lastRun; set { if (SetProperty(ref _lastRun, value)) OnPropertyChanged(nameof(LastRunText)); } }
    public string? LastResult { get => _lastResult; set { if (SetProperty(ref _lastResult, value)) OnPropertyChanged(nameof(LastRunText)); } }

    [JsonIgnore]
    public string LastRunText => LastRun is { } t ? $"Zuletzt: {t:dd.MM.yyyy HH:mm} – {LastResult}" : "Noch nie ausgeführt";

    public BackupProfile Clone() => new()
    {
        Name = Name + " (Kopie)",
        Source = Source,
        Target = Target,
        Mode = Mode,
        Retries = Retries,
        WaitSeconds = WaitSeconds,
        UseMultithreading = UseMultithreading,
        Threads = Threads,
        ExcludeHiddenAndSystem = ExcludeHiddenAndSystem,
        ExcludeFolders = ExcludeFolders,
        ExcludeFiles = ExcludeFiles,
        WriteLog = WriteLog,
        LogFolder = LogFolder,
    };
}
