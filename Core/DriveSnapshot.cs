using System.IO;

namespace DiskAtlas.Core;

public sealed record DriveSnapshot(string Path, string Label, long TotalBytes, long FreeBytes)
{
    public static IReadOnlyList<DriveSnapshot> ReadAll()
    {
        var snapshots = new List<DriveSnapshot>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.DriveType is not (DriveType.Fixed or DriveType.Removable) || !drive.IsReady) continue;
                snapshots.Add(new(drive.Name, drive.VolumeLabel, drive.TotalSize, drive.AvailableFreeSpace));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            { /* An unavailable drive is removed from the next snapshot. */ }
        }
        return snapshots;
    }
}
