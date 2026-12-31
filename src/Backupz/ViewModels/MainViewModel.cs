using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using Backupz.Infrastructure;
using Backupz.Models;
using Backupz.Services;

namespace Backupz.ViewModels;

public enum StatusKind { Info, Running, Success, Warning, Error }

public sealed record ModeOption(CopyMode Value, string Label, string Description);

public sealed class MainViewModel : ObservableObject
{
    private const int MaxOutputLines = 20_000;

    private readonly ConcurrentQueue<string> _pendingLines = new();
    private readonly DispatcherTimer _flushTimer;
    private CancellationTokenSource? _cts;

    private BackupProfile? _selectedProfile;
    private bool _isRunning;
    private string _statusText = "Bereit.";
    private StatusKind _statusKind = StatusKind.Info;

    public MainViewModel()
    {
        try
        {
            var loaded = ProfileStore.Load(out var errors);
            foreach (var profile in loaded)
                Profiles.Add(profile);
            if (errors.Count > 0)
                MessageBox.Show("Einige Profile konnten nicht geladen werden:\n\n" + string.Join("\n", errors) +
                                $"\n\nDatei: {AppPaths.ProfilesFile}",
                                AppInfo.ShortName, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Die Profile konnten nicht geladen werden:\n{ex.Message}\n\nDatei: {AppPaths.ProfilesFile}",
                            AppInfo.ShortName, MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        SelectedProfile = Profiles.FirstOrDefault();

        _flushTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        _flushTimer.Tick += (_, _) => FlushOutput();
        _flushTimer.Start();

        AddProfileCommand = new RelayCommand(AddProfile, () => !IsRunning);
        DuplicateProfileCommand = new RelayCommand(DuplicateProfile, () => !IsRunning && HasSelection);
        DeleteProfileCommand = new RelayCommand(DeleteProfile, () => !IsRunning && HasSelection);
        SaveCommand = new RelayCommand(() => { if (Save()) SetStatus("Profile gespeichert.", StatusKind.Success); });
        BrowseSourceCommand = new RelayCommand(() => Browse(p => p.Source, (p, v) => p.Source = v), () => HasSelection);
        BrowseTargetCommand = new RelayCommand(() => Browse(p => p.Target, (p, v) => p.Target = v), () => HasSelection);
        BrowseLogFolderCommand = new RelayCommand(() => Browse(p => RobocopyCommand.GetLogFolder(p), (p, v) => p.LogFolder = v), () => HasSelection);
        RunCommand = new AsyncRelayCommand(() => RunAsync(dryRun: false), () => !IsRunning && HasSelection);
        DryRunCommand = new AsyncRelayCommand(() => RunAsync(dryRun: true), () => !IsRunning && HasSelection);
        CancelCommand = new RelayCommand(Cancel, () => IsRunning);
        CopyCommandLineCommand = new RelayCommand(() => Clipboard.SetText(CommandPreview), () => HasSelection);
        OpenLogFolderCommand = new RelayCommand(OpenLogFolder, () => HasSelection);
        ClearOutputCommand = new RelayCommand(Output.Clear);
    }

    // ---------------------------------------------------------------- Eigenschaften

    public ObservableCollection<BackupProfile> Profiles { get; } = [];
    public BulkObservableCollection<string> Output { get; } = [];

    public IReadOnlyList<ModeOption> ModeOptions { get; } =
    [
        new(CopyMode.Mirror, "Spiegeln (/MIR)", "Ziel wird exakt wie die Quelle. Dateien, die in der Quelle fehlen, werden im Ziel gelöscht."),
        new(CopyMode.Copy, "Kopieren (/E)", "Kopiert neue und geänderte Dateien inkl. Unterordner. Im Ziel wird nichts gelöscht."),
        new(CopyMode.Move, "Verschieben (/E /MOVE)", "Kopiert alles und löscht die Dateien danach in der Quelle."),
    ];

    public BackupProfile? SelectedProfile
    {
        get => _selectedProfile;
        set
        {
            if (_selectedProfile is not null)
                _selectedProfile.PropertyChanged -= OnProfileChanged;
            if (!SetProperty(ref _selectedProfile, value)) return;
            if (value is not null)
                value.PropertyChanged += OnProfileChanged;

            OnPropertyChanged(nameof(HasSelection));
            OnPropertyChanged(nameof(CanEdit));
            OnProfileChanged(this, new PropertyChangedEventArgs(null));
        }
    }

    public bool HasSelection => SelectedProfile is not null;
    public bool CanEdit => HasSelection && !IsRunning;

    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (!SetProperty(ref _isRunning, value)) return;
            OnPropertyChanged(nameof(CanEdit));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public string StatusText { get => _statusText; private set => SetProperty(ref _statusText, value); }
    public StatusKind StatusKind { get => _statusKind; private set => SetProperty(ref _statusKind, value); }

    public string ModeDescription => ModeOptions.FirstOrDefault(m => m.Value == SelectedProfile?.Mode)?.Description ?? "";

    /// <summary>So wird robocopy aufgerufen (Logdatei mit Platzhalter für den Zeitstempel).</summary>
    public string CommandPreview
    {
        get
        {
            if (SelectedProfile is not { } p) return "";
            var log = p.WriteLog ? Path.Combine(RobocopyCommand.GetLogFolder(p), $"{p.Name}_<Datum>.log") : null;
            return RobocopyCommand.ToCommandLine(RobocopyCommand.BuildArguments(p, dryRun: false, log));
        }
    }

    public string DefaultLogFolderHint =>
        $"Leer = Standardordner ({AppPaths.DefaultLogFolder}). Relative Pfade gelten ab dem Ordner der EXE.";

    // ---------------------------------------------------------------- Commands

    public ICommand AddProfileCommand { get; }
    public ICommand DuplicateProfileCommand { get; }
    public ICommand DeleteProfileCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand BrowseSourceCommand { get; }
    public ICommand BrowseTargetCommand { get; }
    public ICommand BrowseLogFolderCommand { get; }
    public ICommand RunCommand { get; }
    public ICommand DryRunCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand CopyCommandLineCommand { get; }
    public ICommand OpenLogFolderCommand { get; }
    public ICommand ClearOutputCommand { get; }

    private void OnProfileChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(CommandPreview));
        OnPropertyChanged(nameof(ModeDescription));
    }

    private void AddProfile()
    {
        var profile = new BackupProfile { Name = $"Profil {Profiles.Count + 1}" };
        Profiles.Add(profile);
        SelectedProfile = profile;
    }

    private void DuplicateProfile()
    {
        if (SelectedProfile is null) return;
        var copy = SelectedProfile.Clone();
        Profiles.Insert(Profiles.IndexOf(SelectedProfile) + 1, copy);
        SelectedProfile = copy;
    }

    private void DeleteProfile()
    {
        if (SelectedProfile is not { } profile) return;
        if (MessageBox.Show($"Profil „{profile.Name}“ wirklich löschen?", "Profil löschen",
                            MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        int index = Profiles.IndexOf(profile);
        Profiles.Remove(profile);
        SelectedProfile = Profiles.Count == 0 ? null : Profiles[Math.Min(index, Profiles.Count - 1)];
        Save();
    }

    public bool Save()
    {
        try
        {
            ProfileStore.Save(Profiles);
            return true;
        }
        catch (Exception ex)
        {
            SetStatus($"Speichern fehlgeschlagen: {ex.Message}", StatusKind.Error);
            return false;
        }
    }

    private void Browse(Func<BackupProfile, string> get, Action<BackupProfile, string> set)
    {
        if (SelectedProfile is not { } profile) return;
        var dialog = new OpenFolderDialog { Title = "Ordner oder Laufwerk auswählen" };
        var current = get(profile);
        if (Directory.Exists(current))
            dialog.InitialDirectory = current;
        if (dialog.ShowDialog() == true)
            set(profile, dialog.FolderName);
    }

    private void OpenLogFolder()
    {
        if (SelectedProfile is null) return;
        var folder = RobocopyCommand.GetLogFolder(SelectedProfile);
        Directory.CreateDirectory(folder);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
    }

    private void Cancel()
    {
        _cts?.Cancel();
        SetStatus("Wird abgebrochen …", StatusKind.Warning);
    }

    // ---------------------------------------------------------------- Backup ausführen

    private async Task RunAsync(bool dryRun)
    {
        if (SelectedProfile is not { } profile || IsRunning) return;

        Save();
        Output.Clear();
        IsRunning = true;
        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        try
        {
            // 1. Sicherheitsprüfungen
            SetStatus("Prüfe Quelle und Ziel …", StatusKind.Running);
            Log($"Profil: {profile.Name}");
            Log("Prüfe Quelle und Ziel …");
            var scanProgress = new Progress<long>(n =>
            {
                if (IsRunning) SetStatus($"Prüfe Quelle und Ziel … {n:N0} Dateien gelesen", StatusKind.Running);
            });
            var check = await SafetyCheck.RunAsync(profile, scanProgress, token);

            foreach (var error in check.Errors) Log("FEHLER:  " + error);
            foreach (var warning in check.Warnings) Log("WARNUNG: " + warning);

            if (!check.IsOk)
            {
                SetStatus(check.Errors[0], StatusKind.Error);
                MessageBox.Show(string.Join("\n\n", check.Errors), "Backup kann nicht gestartet werden",
                                MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            if (check.IsCounted)
            {
                Log($"Quelle: {check.SourceFiles:N0} Dateien, {SafetyCheck.FormatBytes(check.SourceBytes)}");
                if (profile.Mode == CopyMode.Mirror) Log($"Im Ziel zu löschen: {check.FilesToDelete:N0} Dateien");
                Log($"Zusätzlich benötigter Platz: {SafetyCheck.FormatBytes(check.RequiredBytes)}");
            }
            if (check.FreeBytes is { } free) Log($"Frei im Ziel: {SafetyCheck.FormatBytes(free)}");

            // 2. Befehl bauen
            var logFile = profile.WriteLog ? RobocopyCommand.CreateLogFileName(profile, DateTime.Now) : null;
            if (logFile is not null)
                Directory.CreateDirectory(Path.GetDirectoryName(logFile)!);
            var arguments = RobocopyCommand.BuildArguments(profile, dryRun, logFile);
            var commandLine = RobocopyCommand.ToCommandLine(arguments);

            // 3. Bestätigung (nicht beim Testlauf – der ändert nichts)
            if (!dryRun && !Confirm(profile, check, commandLine))
            {
                Log("Vom Benutzer abgebrochen.");
                SetStatus("Abgebrochen.", StatusKind.Warning);
                return;
            }

            // 4. robocopy ausführen
            Log("");
            Log("> " + commandLine);
            Log("");
            SetStatus(dryRun ? "Testlauf läuft (es wird nichts verändert) …" : "Backup läuft …", StatusKind.Running);

            int exitCode = await RobocopyRunner.RunAsync(arguments, Log, token);
            var (success, text) = RobocopyCommand.DescribeExitCode(exitCode);

            Log("");
            Log($"robocopy beendet mit Code {exitCode}: {text}");
            if (logFile is not null) Log($"Logdatei: {logFile}");

            if (dryRun)
            {
                SetStatus($"Testlauf fertig – {text}", success ? StatusKind.Success : StatusKind.Error);
            }
            else
            {
                profile.LastRun = DateTime.Now;
                profile.LastResult = success ? "OK" : $"Fehler (Code {exitCode})";
                Save();
                SetStatus(success ? $"Backup erfolgreich – {text}" : $"Backup mit Fehlern – {text}",
                          success ? StatusKind.Success : StatusKind.Error);
            }
        }
        catch (OperationCanceledException)
        {
            Log("*** Abgebrochen ***");
            SetStatus("Abgebrochen.", StatusKind.Warning);
        }
        catch (Exception ex)
        {
            Log("FEHLER: " + ex.Message);
            SetStatus("Fehler: " + ex.Message, StatusKind.Error);
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            IsRunning = false;
        }
    }

    private static bool Confirm(BackupProfile profile, SafetyCheckResult check, string commandLine)
    {
        var text = new StringBuilder();
        text.AppendLine($"{profile.Source}  →  {profile.Target}");
        if (check.IsCounted)
        {
            text.AppendLine();
            text.AppendLine($"Quelle: {check.SourceFiles:N0} Dateien ({SafetyCheck.FormatBytes(check.SourceBytes)})");
            if (profile.Mode == CopyMode.Mirror) text.AppendLine($"Im Ziel zu löschen: {check.FilesToDelete:N0} Dateien");
            text.AppendLine($"Zusätzlich benötigter Platz: {SafetyCheck.FormatBytes(check.RequiredBytes)}");
        }
        if (check.FreeBytes is { } free)
            text.AppendLine($"Frei im Ziel: {SafetyCheck.FormatBytes(free)}");

        if (check.Warnings.Count > 0)
        {
            text.AppendLine();
            foreach (var warning in check.Warnings)
                text.AppendLine("⚠ " + warning);
        }

        text.AppendLine();
        text.AppendLine(commandLine);
        text.AppendLine();
        text.Append("Backup jetzt starten?");

        bool hasWarnings = check.Warnings.Count > 0;
        return MessageBox.Show(text.ToString(), $"Backup „{profile.Name}“ starten",
                               MessageBoxButton.YesNo,
                               hasWarnings ? MessageBoxImage.Warning : MessageBoxImage.Question,
                               hasWarnings ? MessageBoxResult.No : MessageBoxResult.Yes) == MessageBoxResult.Yes;
    }

    // ---------------------------------------------------------------- Ausgabe

    /// <summary>Thread-sicher: Zeilen werden gesammelt und per Timer ins Fenster übernommen.</summary>
    private void Log(string line) => _pendingLines.Enqueue(line);

    /// <summary>Übernimmt alle gesammelten Zeilen mit einem einzigen UI-Update.</summary>
    private void FlushOutput()
    {
        if (_pendingLines.IsEmpty) return;
        var batch = new List<string>(_pendingLines.Count);
        while (_pendingLines.TryDequeue(out var line))
            batch.Add(line);
        Output.AddRange(batch, MaxOutputLines);
    }

    private void SetStatus(string text, StatusKind kind)
    {
        StatusText = text;
        StatusKind = kind;
    }

    /// <summary>Beim Schließen: laufendes Backup abbrechen?</summary>
    public bool ConfirmClose()
    {
        if (IsRunning)
        {
            if (MessageBox.Show("Ein Backup läuft noch. Abbrechen und beenden?", AppInfo.ShortName,
                                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return false;
            _cts?.Cancel();
        }
        Save();
        return true;
    }
}
