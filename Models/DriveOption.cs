using System.IO;

namespace TreeScope.Models;

public sealed class DriveOption
{
    public DriveOption(DriveInfo drive)
    {
        RootPath = drive.RootDirectory.FullName;
        Name = string.IsNullOrWhiteSpace(drive.VolumeLabel)
            ? drive.Name.TrimEnd('\\')
            : $"{drive.Name.TrimEnd('\\')} - {drive.VolumeLabel}";
        TotalSizeBytes = drive.TotalSize;
        FreeSpaceBytes = drive.AvailableFreeSpace;
    }

    public string Name { get; }
    public string RootPath { get; }
    public long TotalSizeBytes { get; }
    public long FreeSpaceBytes { get; }
    public long UsedSpaceBytes => Math.Max(0, TotalSizeBytes - FreeSpaceBytes);
    public double UsedPercent => TotalSizeBytes <= 0 ? 0 : UsedSpaceBytes * 100d / TotalSizeBytes;

    public string DisplayName =>
        $"{Name}  |  {SizeFormatter.Format(FreeSpaceBytes)} free of {SizeFormatter.Format(TotalSizeBytes)}";
}
