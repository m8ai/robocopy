using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace UsbBackup.Gui;

public sealed partial class MainForm : Form
{
    private readonly string _configPath = BackupConfig.DefaultPath;
    private BackupConfig _config;

    // Jobs
    private readonly ListBox _jobList = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    private readonly Button _addJob = new() { Text = "Neu", AutoSize = true };
    private readonly Button _removeJob = new() { Text = "Entfernen", AutoSize = true };

    // Einstellungen
    private readonly TextBox _name = new() { Dock = DockStyle.Fill };
    private readonly TextBox _source = new() { Dock = DockStyle.Fill };
    private readonly TextBox _target = new() { Dock = DockStyle.Fill };
    private readonly TextBox _marker = new() { Dock = DockStyle.Fill, PlaceholderText = "optional, z.B. backup-ziel.txt" };
    private readonly NumericUpDown _retries = new() { Minimum = 0, Maximum = 1000, Width = 70 };
    private readonly NumericUpDown _wait = new() { Minimum = 0, Maximum = 3600, Width = 70 };
    private readonly CheckBox _excludeHidden = new() { Text = "Versteckte und Systemdateien auslassen (/XA:SH)", AutoSize = true };
    private readonly TextBox _extra = new() { Dock = DockStyle.Fill, PlaceholderText = "z.B. /XD Temp /MT:8" };

    // Aktionen
    private readonly Button _save = new() { Text = "Speichern", AutoSize = true };
    private readonly Button _preview = new() { Text = "Vorschau", AutoSize = true };
    private readonly Button _dryRun = new() { Text = "Testlauf (/L)", AutoSize = true };
    private readonly Button _run = new() { Text = "Backup starten", AutoSize = true, Font = new Font("Segoe UI", 9, FontStyle.Bold) };
    private readonly Button _runAll = new() { Text = "Alle Jobs starten", AutoSize = true };
    private readonly Button _cancel = new() { Text = "Abbrechen", AutoSize = true, Enabled = false };
    private readonly LinkLabel _openLogs = new() { Text = "Log-Ordner öffnen", AutoSize = true, Anchor = AnchorStyles.Right };

    private readonly ProgressBar _progress = new() { Dock = DockStyle.Fill, Style = ProgressBarStyle.Blocks, Height = 18 };
    private readonly Label _status = new() { Dock = DockStyle.Fill, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft, Text = "Bereit." };
    private readonly TextBox _output = new()
    {
        Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false,
        Font = new Font("Consolas", 9), BackColor = Color.FromArgb(30, 30, 30), ForeColor = Color.Gainsboro,
    };

    private readonly ConcurrentQueue<string> _pendingLines = new();
    private readonly System.Windows.Forms.Timer _flushTimer = new() { Interval = 150 };

    private BackupJob? _currentJob;
    private bool _loadingFields;
    private CancellationTokenSource? _cts;

    public MainForm()
    {
        Text = "UsbBackup – Spiegelung mit robocopy";
        Font = new Font("Segoe UI", 9);
        ClientSize = new Size(980, 680);
        MinimumSize = new Size(760, 520);
        StartPosition = FormStartPosition.CenterScreen;

        BuildLayout();
        WireEvents();

        try
        {
            _config = BackupConfig.LoadOrDefault(_configPath);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"backup.json konnte nicht gelesen werden:\n{ex.Message}\n\nEs wird eine neue Konfiguration verwendet.",
                            Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _config = BackupConfig.CreateDefault();
        }

        foreach (var job in _config.Jobs)
            _jobList.Items.Add(job);
        if (_jobList.Items.Count > 0)
            _jobList.SelectedIndex = 0;
        else
            SetFieldsEnabled(false);

        _flushTimer.Start();
    }

    // ---------------------------------------------------------------- Layout

    private void BuildLayout()
    {
        var jobsBox = new GroupBox { Text = "Backup-Jobs", Dock = DockStyle.Fill, Padding = new Padding(8) };
        var jobButtons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0, 6, 0, 0) };
        jobButtons.Controls.AddRange([_addJob, _removeJob]);
        jobsBox.Controls.Add(_jobList);
        jobsBox.Controls.Add(jobButtons);

        var settings = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, AutoSize = true, Padding = new Padding(4) };
        settings.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        settings.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        AddRow(settings, "Name:", _name);
        AddRow(settings, "Quelle:", _source, BrowseButton(_source));
        AddRow(settings, "Ziel (USB):", _target, BrowseButton(_target));
        AddRow(settings, "Markierungsdatei im Ziel:", _marker);

        var retryPanel = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty, WrapContents = false };
        retryPanel.Controls.AddRange([
            _retries, new Label { Text = "Wartezeit (s):", AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(12, 6, 0, 0) },
            _wait,
        ]);
        AddRow(settings, "Wiederholungen (/R):", retryPanel);
        AddRow(settings, "", _excludeHidden);
        AddRow(settings, "Weitere robocopy-Optionen:", _extra);

        var settingsBox = new GroupBox { Text = "Einstellungen", Dock = DockStyle.Fill, Padding = new Padding(8), AutoSize = true };
        settingsBox.Controls.Add(settings);

        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        actions.Controls.AddRange([_save, _preview, _dryRun, _run, _runAll, _cancel]);

        var top = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, AutoSize = true };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 260));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        top.Controls.Add(jobsBox, 0, 0);
        top.SetRowSpan(jobsBox, 2);
        top.Controls.Add(settingsBox, 1, 0);
        top.Controls.Add(actions, 1, 1);

        var statusRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, Height = 28 };
        statusRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 180));
        statusRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        statusRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        statusRow.Controls.Add(_progress, 0, 0);
        statusRow.Controls.Add(_status, 1, 0);
        statusRow.Controls.Add(_openLogs, 2, 0);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, Padding = new Padding(8) };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.Controls.Add(top, 0, 0);
        root.Controls.Add(statusRow, 0, 1);
        root.Controls.Add(_output, 0, 2);

        Controls.Add(root);
    }

    private static void AddRow(TableLayoutPanel table, string label, Control control, Control? extra = null)
    {
        int row = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
        table.Controls.Add(control, 1, row);
        if (extra is not null)
            table.Controls.Add(extra, 2, row);
    }

    private Button BrowseButton(TextBox target)
    {
        var button = new Button { Text = "…", Width = 32 };
        button.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog { Description = "Ordner oder Laufwerk auswählen", UseDescriptionForTitle = true };
            if (Directory.Exists(target.Text))
                dialog.InitialDirectory = target.Text;
            if (dialog.ShowDialog(this) == DialogResult.OK)
                target.Text = dialog.SelectedPath;
        };
        return button;
    }

    // ---------------------------------------------------------------- Events

    private void WireEvents()
    {
        _jobList.SelectedIndexChanged += (_, _) =>
        {
            if (_loadingFields) return;
            CommitFields();
            LoadFields(_jobList.SelectedItem as BackupJob);
        };

        _addJob.Click += (_, _) =>
        {
            CommitFields();
            var job = new BackupJob { Name = $"Job {_config.Jobs.Count + 1}" };
            _config.Jobs.Add(job);
            _jobList.Items.Add(job);
            _jobList.SelectedItem = job;
            _source.Focus();
        };

        _removeJob.Click += (_, _) =>
        {
            if (_jobList.SelectedItem is not BackupJob job) return;
            if (MessageBox.Show(this, $"Job '{job.Name}' entfernen?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
            _currentJob = null;
            _config.Jobs.Remove(job);
            _jobList.Items.Remove(job);
            if (_jobList.Items.Count > 0)
                _jobList.SelectedIndex = 0;
            else
                LoadFields(null);
        };

        _save.Click += (_, _) => { if (SaveConfig()) SetStatus("Gespeichert.", Color.DarkGreen); };
        _preview.Click += async (_, _) => await RunJobsAsync(SelectedJobs(), RunMode.PreviewOnly);
        _dryRun.Click += async (_, _) => await RunJobsAsync(SelectedJobs(), RunMode.DryRun);
        _run.Click += async (_, _) => await RunJobsAsync(SelectedJobs(), RunMode.Backup);
        _runAll.Click += async (_, _) => { CommitFields(); await RunJobsAsync(_config.Jobs.ToList(), RunMode.Backup); };
        _cancel.Click += (_, _) => { _cts?.Cancel(); SetStatus("Wird abgebrochen …", Color.DarkOrange); };

        _openLogs.LinkClicked += (_, _) =>
        {
            var dir = LogDirectory();
            if (dir is null) { MessageBox.Show(this, "In backup.json ist kein LogDirectory eingetragen.", Text); return; }
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo("explorer.exe", dir) { UseShellExecute = true });
        };

        _flushTimer.Tick += (_, _) => FlushOutput();

        FormClosing += (_, e) =>
        {
            if (_cts is not null)
            {
                if (MessageBox.Show(this, "Ein Backup läuft noch. Abbrechen und beenden?", Text,
                                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }
                _cts.Cancel();
            }
            SaveConfig(showErrors: false);
        };
    }

    private List<BackupJob> SelectedJobs()
    {
        CommitFields();
        return _jobList.SelectedItem is BackupJob job ? [job] : [];
    }

    // ---------------------------------------------------------------- Felder <-> Job

    private void LoadFields(BackupJob? job)
    {
        _currentJob = job;
        SetFieldsEnabled(job is not null);
        job ??= new BackupJob { Name = "" };
        _name.Text = job.Name;
        _source.Text = job.Source;
        _target.Text = job.Target;
        _marker.Text = job.TargetMarkerFile ?? "";
        _retries.Value = Math.Clamp(job.Retries, (int)_retries.Minimum, (int)_retries.Maximum);
        _wait.Value = Math.Clamp(job.WaitSeconds, (int)_wait.Minimum, (int)_wait.Maximum);
        _excludeHidden.Checked = job.ExcludeHiddenAndSystem;
        _extra.Text = string.Join(' ', job.ExtraOptions.Select(o => o.Contains(' ') ? $"\"{o}\"" : o));
    }

    private void CommitFields()
    {
        if (_currentJob is not { } job) return;
        job.Name = _name.Text.Trim();
        job.Source = _source.Text.Trim();
        job.Target = _target.Text.Trim();
        job.TargetMarkerFile = string.IsNullOrWhiteSpace(_marker.Text) ? null : _marker.Text.Trim();
        job.Retries = (int)_retries.Value;
        job.WaitSeconds = (int)_wait.Value;
        job.ExcludeHiddenAndSystem = _excludeHidden.Checked;
        job.ExtraOptions = Regex.Matches(_extra.Text, "\"[^\"]*\"|\\S+").Select(m => m.Value.Trim('"')).ToList();

        // Listeneintrag aktualisieren (Name/Pfade können sich geändert haben)
        int index = _jobList.Items.IndexOf(job);
        if (index >= 0)
        {
            _loadingFields = true;
            _jobList.Items[index] = job;
            _loadingFields = false;
        }
    }

    private void SetFieldsEnabled(bool enabled)
    {
        foreach (Control c in new Control[] { _name, _source, _target, _marker, _retries, _wait, _excludeHidden, _extra })
            c.Enabled = enabled;
    }

    private bool SaveConfig(bool showErrors = true)
    {
        CommitFields();
        try
        {
            _config.Save(_configPath);
            return true;
        }
        catch (Exception ex) when (showErrors)
        {
            MessageBox.Show(this, $"Speichern fehlgeschlagen:\n{ex.Message}", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
        catch
        {
            return false;
        }
    }

    // ---------------------------------------------------------------- Backup

    private enum RunMode { PreviewOnly, DryRun, Backup }

    private async Task RunJobsAsync(List<BackupJob> jobs, RunMode mode)
    {
        if (jobs.Count == 0 || _cts is not null) return;
        SaveConfig(showErrors: false);

        _output.Clear();
        _cts = new CancellationTokenSource();
        SetBusy(true);

        string? logFile = mode == RunMode.PreviewOnly ? null : RobocopyRunner.CreateLogFile(LogDirectory());
        bool allOk = true;
        try
        {
            foreach (var job in jobs)
            {
                _cts.Token.ThrowIfCancellationRequested();
                Log($"=== {job.Name}: {job.Source}  ->  {job.Target} ===");
                allOk &= await RunJobAsync(job, mode, logFile, askConfirm: jobs.Count == 1, _cts.Token);
                Log("");
            }

            if (logFile is not null)
                Log($"Log: {logFile}");

            if (allOk)
                SetStatus(mode switch
                {
                    RunMode.PreviewOnly => "Vorschau fertig.",
                    RunMode.DryRun => "Testlauf fertig – es wurde nichts verändert.",
                    _ => "Backup erfolgreich abgeschlossen.",
                }, Color.DarkGreen);
            else
                SetStatus("Es gab Fehler oder Abbrüche – siehe Ausgabe.", Color.Firebrick);
        }
        catch (OperationCanceledException)
        {
            Log("*** Abgebrochen ***");
            SetStatus("Abgebrochen.", Color.DarkOrange);
        }
        catch (Exception ex)
        {
            Log($"Fehler: {ex.Message}");
            SetStatus($"Fehler: {ex.Message}", Color.Firebrick);
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            SetBusy(false);
        }
    }

    private async Task<bool> RunJobAsync(BackupJob job, RunMode mode, string? logFile, bool askConfirm, CancellationToken token)
    {
        if (JobValidator.Validate(job) is { } error)
            return Error(error);

        SetStatus($"{job.Name}: vergleiche Quelle und Ziel …", SystemColors.ControlText);
        Log("Vergleiche Quelle und Ziel …");
        var preview = await Task.Run(() => MirrorPreview.Create(job), token);
        Log($"  Dateien in Quelle:        {preview.SourceFiles:N0}");
        Log($"  Neu/geändert (kopieren):  {preview.NewOrChanged:N0}  ({JobValidator.FormatBytes(preview.BytesToCopy)})");
        Log($"  Im Ziel zu löschen:       {preview.ToDelete:N0}");

        if (preview.SourceFiles == 0)
            return Error(JobValidator.EmptySourceMessage);

        if (mode == RunMode.PreviewOnly)
            return true;

        if (preview.NewOrChanged == 0 && preview.ToDelete == 0)
        {
            Log("Backup ist bereits aktuell.");
            return true;
        }

        if (mode == RunMode.Backup)
        {
            if (preview.ToDelete >= _config.DeleteWarningThreshold
                && MessageBox.Show(this,
                       $"Achtung: Auf {job.Target} würden {preview.ToDelete:N0} Dateien GELÖSCHT, " +
                       "weil sie in der Quelle nicht mehr vorhanden sind.\n\nTrotzdem fortfahren?",
                       $"{job.Name} – viele Löschungen", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                       MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return Error("Vom Benutzer abgebrochen.");

            if (askConfirm
                && MessageBox.Show(this,
                       $"{job.Source}  →  {job.Target}\n\n" +
                       $"Kopieren: {preview.NewOrChanged:N0} Dateien ({JobValidator.FormatBytes(preview.BytesToCopy)})\n" +
                       $"Löschen im Ziel: {preview.ToDelete:N0} Dateien\n\nBackup jetzt starten?",
                       job.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return Error("Vom Benutzer abgebrochen.");
        }

        var arguments = RobocopyRunner.BuildArguments(job, logFile, listOnly: mode == RunMode.DryRun, noProgress: true);
        Log($"robocopy {string.Join(' ', arguments.Select(a => a.Contains(' ') ? $"\"{a}\"" : a))}");
        SetStatus($"{job.Name}: robocopy läuft …", SystemColors.ControlText);

        int code = await RobocopyRunner.RunAsync(arguments, Log, token);
        Log($"robocopy Exitcode {code}: {RobocopyRunner.DescribeExitCode(code)}");
        return code < 8;
    }

    private bool Error(string message)
    {
        Log("FEHLER: " + message);
        SetStatus(message, Color.Firebrick);
        return false;
    }

    // ---------------------------------------------------------------- Hilfen

    private string? LogDirectory()
    {
        var dir = _config.LogDirectory;
        if (string.IsNullOrWhiteSpace(dir)) return null;
        return Path.IsPathRooted(dir) ? dir : Path.Combine(AppContext.BaseDirectory, dir);
    }

    private void Log(string line) => _pendingLines.Enqueue(line);

    private void FlushOutput()
    {
        if (_pendingLines.IsEmpty) return;
        var lines = new List<string>();
        while (_pendingLines.TryDequeue(out var line))
            lines.Add(line);
        _output.AppendText(string.Join(Environment.NewLine, lines) + Environment.NewLine);
    }

    private void SetBusy(bool busy)
    {
        foreach (Control c in new Control[] { _save, _preview, _dryRun, _run, _runAll, _addJob, _removeJob, _jobList })
            c.Enabled = !busy;
        SetFieldsEnabled(!busy && _currentJob is not null);
        _cancel.Enabled = busy;
        _progress.Style = busy ? ProgressBarStyle.Marquee : ProgressBarStyle.Blocks;
        _progress.MarqueeAnimationSpeed = busy ? 30 : 0;
        UseWaitCursor = false;
    }

    private void SetStatus(string text, Color color)
    {
        _status.Text = text;
        _status.ForeColor = color;
    }
}
