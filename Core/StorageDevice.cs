using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace DiskAtlas.Core;

internal static class StorageDevice
{
    private const uint QueryStorageProperty = 0x002D1400;
    private const int SeekPenaltyProperty = 7;
    private const uint ShareReadWrite = 3;
    private const uint OpenExisting = 3;

    public static bool HasNoSeekPenalty(string path)
    {
        if (!OperatingSystem.IsWindows()) return false;
        var root = Path.GetPathRoot(path);
        if (root is not { Length: 3 } || root[1] != ':' || new DriveInfo(root).DriveType != DriveType.Fixed)
            return false;

        using var volume = CreateFileW(@"\\.\" + root[..2], 0, ShareReadWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
        if (volume.IsInvalid) return false;

        byte[] response = new byte[12];
        int[] request = [SeekPenaltyProperty, 0, 0];
        return DeviceIoControl(volume, QueryStorageProperty, request, 12, response, (uint)response.Length,
            out uint returned, IntPtr.Zero) && returned >= 9 && response[8] == 0;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share,
        IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint controlCode, int[] request,
        uint requestSize, [Out] byte[] response, uint responseSize, out uint returned, IntPtr overlapped);
}
