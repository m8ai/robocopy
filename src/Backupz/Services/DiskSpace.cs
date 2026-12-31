using System.Runtime.InteropServices;

namespace Backupz.Services;

/// <summary>Freier und belegter Platz eines Laufwerks (auch Netzwerkpfade, die DriveInfo nicht kann).</summary>
public static class DiskSpace
{
    /// <returns>null, wenn der Platz nicht ermittelt werden kann.</returns>
    public static (long Free, long Used)? Get(string path)
    {
        // Der Zielordner muss noch nicht existieren: nächsten vorhandenen Ordner darüber nehmen.
        var folder = Path.GetFullPath(path);
        while (!Directory.Exists(folder))
        {
            if (Path.GetDirectoryName(folder) is not { Length: > 0 } parent) return null;
            folder = parent;
        }

        if (!Path.EndsInDirectorySeparator(folder)) folder += Path.DirectorySeparatorChar;
        return GetDiskFreeSpaceEx(folder, out ulong available, out ulong total, out ulong free)
            ? ((long)available, (long)(total - Math.Min(free, total)))
            : null;
    }

    [DllImport("kernel32.dll", EntryPoint = "GetDiskFreeSpaceExW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetDiskFreeSpaceEx(string directory, out ulong available, out ulong total, out ulong free);
}
