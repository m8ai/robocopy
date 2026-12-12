namespace UsbBackup.Services;

public static class AppPaths
{
    public static string DataFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "UsbBackup");

    public static string ProfilesFile => Path.Combine(DataFolder, "profiles.json");

    public static string DefaultLogFolder => Path.Combine(DataFolder, "Logs");
}
