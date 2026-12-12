namespace Backupz.Services;

public static class AppPaths
{
    private static readonly string AppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    public static string DataFolder { get; } = Path.Combine(AppData, "backupz");

    /// <summary>Ordner der Vorgängerversion (UsbBackup) – wird beim Start übernommen.</summary>
    private static string LegacyDataFolder => Path.Combine(AppData, "UsbBackup");

    public static string ProfilesFile => Path.Combine(DataFolder, "profiles.json");

    public static string DefaultLogFolder => Path.Combine(DataFolder, "Logs");

    /// <summary>Übernimmt Profile und Logs aus %APPDATA%\UsbBackup, falls noch kein backupz-Ordner existiert.</summary>
    public static void MigrateLegacyData()
    {
        try
        {
            if (Directory.Exists(LegacyDataFolder) && !Directory.Exists(DataFolder))
                Directory.Move(LegacyDataFolder, DataFolder);
        }
        catch (IOException)
        {
            // Nicht kritisch: dann startet backupz mit Standardprofil.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
