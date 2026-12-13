namespace Backupz.Services;

public static class AppPaths
{
    private static readonly string AppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    /// <summary>Ordner der backupz.exe.</summary>
    public static string AppFolder { get; } = AppContext.BaseDirectory;

    /// <summary>Alle Profile in einer Datei neben der EXE.</summary>
    public static string ProfilesFile => Path.Combine(AppFolder, "backupz-profiles.json");

    /// <summary>Datenordner in %APPDATA% (Standard-Logordner).</summary>
    public static string DataFolder { get; } = Path.Combine(AppData, "backupz");

    public static string DefaultLogFolder => Path.Combine(DataFolder, "Logs");

    // Speicherorte älterer Versionen – werden beim ersten Start übernommen.
    public static string LegacyProfilesFolder => Path.Combine(DataFolder, "profiles");          // 1.2
    public static string[] LegacyProfilesFiles =>
    [
        Path.Combine(DataFolder, "profiles.json"),                                              // 1.1
        Path.Combine(AppData, "UsbBackup", "profiles.json"),                                    // 1.0
    ];
}
