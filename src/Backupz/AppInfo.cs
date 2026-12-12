using System.Reflection;

namespace Backupz;

public static class AppInfo
{
    public const string Name = "backupz - the robocopy gui";
    public const string ShortName = "backupz";

    public static string VersionText { get; } =
        "Version " + (Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "?");
}
