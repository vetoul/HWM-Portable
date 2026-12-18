using System.Runtime.InteropServices;

namespace Hwm.Host;

public sealed record StorageFolder(ulong? FreeBytes, string? Problem)
{
    public static StorageFolder Check(string path)
    {
        if (!Path.IsPathFullyQualified(path) || !char.IsAsciiLetter(path[0]) || path[1] != ':')
            return new(null, "Choose a folder on a local drive.");

        try
        {
            var folder = new DirectoryInfo(path);
            if (!folder.Exists) return new(null, "Choose an existing folder you can access.");
            if (new DriveInfo(folder.Root.FullName).DriveType != DriveType.Fixed)
                return new(null, "Choose a fixed drive.");

            // Query the folder itself. A mounted volume can have different free space from its parent.
            if (GetDiskFreeSpaceExW(folder.FullName, out var available, IntPtr.Zero, IntPtr.Zero))
                return new(available, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Do not expose the selected path or the OS exception in diagnostics.
        }
        return new(null, "Windows could not check this folder. Check permissions or choose another folder.");
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern bool GetDiskFreeSpaceExW(string directory, out ulong available, IntPtr total, IntPtr free);
}
