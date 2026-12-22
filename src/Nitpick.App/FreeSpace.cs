using System.Runtime.InteropServices;

namespace Nitpick.App;

/// <summary>Space left for new files. Unlike <see cref="DriveInfo"/>, this also works for network folders.</summary>
internal static class FreeSpace
{
    /// <returns>Bytes, or null if the folder cannot be reached.</returns>
    internal static long? In(string folder) => GetDiskFreeSpaceEx(folder, out long available, 0, 0) ? available : null;

    [DllImport("kernel32.dll", EntryPoint = "GetDiskFreeSpaceExW", CharSet = CharSet.Unicode)]
    private static extern bool GetDiskFreeSpaceEx(string folder, out long available, nint total, nint free);
}
