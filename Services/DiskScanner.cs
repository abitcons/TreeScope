using System.Diagnostics;
using System.IO;
using System.Security;
using TreeScope.Models;

namespace TreeScope.Services;

public sealed class DiskScanner
{
    private const int LargestFileLimit = 100;

    public Task<ScanResult> ScanAsync(
        string rootPath,
        bool includeFilesInTree,
        Action<ScanProgressInfo>? progress,
        CancellationToken cancellationToken)
    {
        return Task.Run(() => Scan(rootPath, includeFilesInTree, progress, cancellationToken), cancellationToken);
    }

    private static ScanResult Scan(
        string rootPath,
        bool includeFilesInTree,
        Action<ScanProgressInfo>? progress,
        CancellationToken cancellationToken)
    {
        var state = new ScanState(progress);
        var elapsed = Stopwatch.StartNew();
        var root = ScanDirectory(new DirectoryInfo(rootPath), includeFilesInTree, state, cancellationToken);
        state.UpdatePartialRoot(root);

        elapsed.Stop();
        ApplyPercentages(root, root.SizeBytes);

        var extensionStats = state.ExtensionStats
            .Select(pair => new ExtensionStat
            {
                Extension = pair.Key,
                FileCount = pair.Value.FileCount,
                SizeBytes = pair.Value.SizeBytes,
                PercentOfTotal = root.SizeBytes <= 0 ? 0 : pair.Value.SizeBytes * 100d / root.SizeBytes
            })
            .OrderByDescending(stat => stat.SizeBytes)
            .ThenBy(stat => stat.Extension)
            .ToList();

        var largestFiles = state.LargestFiles.UnorderedItems
            .Select(item => item.Element)
            .OrderByDescending(item => item.SizeBytes)
            .ThenBy(item => item.FullPath)
            .ToList();

        return new ScanResult(root, extensionStats, largestFiles, state.ErrorCount, elapsed.Elapsed);
    }

    private static DiskItem ScanDirectory(
        DirectoryInfo directory,
        bool includeFilesInTree,
        ScanState state,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        state.DirectoriesScanned++;
        state.Report(directory.FullName);

        var node = new DiskItem
        {
            Name = string.IsNullOrWhiteSpace(directory.Name) ? directory.FullName : directory.Name,
            FullPath = directory.FullName,
            IsDirectory = true,
            LastWriteTime = SafeGetLastWriteTime(directory)
        };

        var children = new List<DiskItem>();

        foreach (var file in SafeEnumerateFiles(directory, state))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var size = SafeGetFileSize(file, state);
            var fileItem = new DiskItem
            {
                Name = file.Name,
                FullPath = file.FullName,
                IsDirectory = false,
                SizeBytes = size,
                FileCount = 1,
                LastWriteTime = SafeGetLastWriteTime(file)
            };

            node.SizeBytes += size;
            node.FileCount++;
            state.FilesFound++;
            state.BytesScanned += size;
            TrackExtension(file.Extension, size, state);
            TrackLargestFile(fileItem, state);

            if (includeFilesInTree)
            {
                children.Add(fileItem);
            }

            state.Report(file.FullName);
        }

        foreach (var childDirectory in SafeEnumerateDirectories(directory, state))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (IsReparsePoint(childDirectory))
            {
                continue;
            }

            var child = ScanDirectory(childDirectory, includeFilesInTree, state, cancellationToken);
            node.SizeBytes += child.SizeBytes;
            node.FileCount += child.FileCount;
            node.FolderCount += child.FolderCount + 1;
            children.Add(child);
        }

        foreach (var child in children
                     .OrderByDescending(child => child.IsDirectory)
                     .ThenByDescending(child => child.SizeBytes)
                     .ThenBy(child => child.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            node.Children.Add(child);
        }

        return node;
    }

    private static IEnumerable<FileInfo> SafeEnumerateFiles(DirectoryInfo directory, ScanState state)
    {
        try
        {
            return directory.EnumerateFiles("*", SearchOption.TopDirectoryOnly).ToArray();
        }
        catch (Exception ex) when (IsExpectedScanException(ex))
        {
            state.ErrorCount++;
            return [];
        }
    }

    private static IEnumerable<DirectoryInfo> SafeEnumerateDirectories(DirectoryInfo directory, ScanState state)
    {
        try
        {
            return directory.EnumerateDirectories("*", SearchOption.TopDirectoryOnly).ToArray();
        }
        catch (Exception ex) when (IsExpectedScanException(ex))
        {
            state.ErrorCount++;
            return [];
        }
    }

    private static long SafeGetFileSize(FileInfo file, ScanState state)
    {
        try
        {
            return file.Length;
        }
        catch (Exception ex) when (IsExpectedScanException(ex))
        {
            state.ErrorCount++;
            return 0;
        }
    }

    private static DateTime SafeGetLastWriteTime(FileSystemInfo info)
    {
        try
        {
            return info.LastWriteTime;
        }
        catch (Exception ex) when (IsExpectedScanException(ex))
        {
            return DateTime.MinValue;
        }
    }

    private static bool IsReparsePoint(FileSystemInfo info)
    {
        try
        {
            return (info.Attributes & FileAttributes.ReparsePoint) != 0;
        }
        catch (Exception ex) when (IsExpectedScanException(ex))
        {
            return true;
        }
    }

    private static bool IsExpectedScanException(Exception ex) =>
        ex is UnauthorizedAccessException or IOException or SecurityException or PathTooLongException;

    private static void TrackExtension(string extension, long size, ScanState state)
    {
        var key = string.IsNullOrWhiteSpace(extension) ? "[no extension]" : extension.ToLowerInvariant();
        if (!state.ExtensionStats.TryGetValue(key, out var stat))
        {
            stat = new ExtensionAccumulator();
            state.ExtensionStats[key] = stat;
        }

        stat.FileCount++;
        stat.SizeBytes += size;
    }

    private static void TrackLargestFile(DiskItem file, ScanState state)
    {
        if (state.LargestFiles.Count < LargestFileLimit)
        {
            state.LargestFiles.Enqueue(file, file.SizeBytes);
            return;
        }

        if (state.LargestFiles.TryPeek(out _, out var smallestSize) && file.SizeBytes > smallestSize)
        {
            state.LargestFiles.Dequeue();
            state.LargestFiles.Enqueue(file, file.SizeBytes);
        }
    }

    private static void ApplyPercentages(DiskItem node, long rootSize)
    {
        node.PercentOfRoot = rootSize <= 0 ? 0 : node.SizeBytes * 100d / rootSize;
        foreach (var child in node.Children)
        {
            ApplyPercentages(child, rootSize);
        }
    }

    private sealed class ExtensionAccumulator
    {
        public long SizeBytes { get; set; }
        public int FileCount { get; set; }
    }

    private sealed class ScanState(Action<ScanProgressInfo>? progress)
    {
        private readonly Stopwatch _lastReport = Stopwatch.StartNew();
        private readonly Action<ScanProgressInfo>? _progress = progress;

        public Dictionary<string, ExtensionAccumulator> ExtensionStats { get; } = new(StringComparer.OrdinalIgnoreCase);
        public PriorityQueue<DiskItem, long> LargestFiles { get; } = new();
        public DiskItem? PartialRoot { get; set; }
        public object PartialRootLock { get; } = new();
        public int DirectoriesScanned { get; set; }
        public int FilesFound { get; set; }
        public long BytesScanned { get; set; }
        public int ErrorCount { get; set; }

        
        private DiskItem CloneAndApplyPercentages(DiskItem item, long rootSize)
        {
            var clone = new DiskItem
            {
                Name = item.Name,
                FullPath = item.FullPath,
                IsDirectory = item.IsDirectory,
                SizeBytes = item.SizeBytes,
                FileCount = item.FileCount,
                FolderCount = item.FolderCount,
                LastWriteTime = item.LastWriteTime,
                PercentOfRoot = rootSize <= 0 ? 0 : item.SizeBytes * 100d / rootSize
            };

            foreach (var child in item.Children)
            {
                clone.Children.Add(CloneAndApplyPercentages(child, rootSize));
            }

            return clone;
        }


        public void UpdatePartialRoot(DiskItem root)
        {
            lock (PartialRootLock)
            {
                PartialRoot = root;
            }
        }
public void Report(string currentPath)
        {
            if (_progress is null || _lastReport.ElapsedMilliseconds < 200)
            {
                return;
            }

            _lastReport.Restart();
            DiskItem? partialRoot = null;
            lock (PartialRootLock)
            {
                if (PartialRoot is not null)
                {
                    partialRoot = CloneAndApplyPercentages(PartialRoot, PartialRoot.SizeBytes);
                }
            }

            _progress(new ScanProgressInfo(currentPath, DirectoriesScanned, FilesFound, BytesScanned, partialRoot));
        }
    }
}

public sealed record ScanProgressInfo(string CurrentPath, int DirectoriesScanned, int FilesFound, long BytesScanned, DiskItem? PartialRoot = null);

public sealed record ScanResult(
    DiskItem Root,
    IReadOnlyList<ExtensionStat> ExtensionStats,
    IReadOnlyList<DiskItem> LargestFiles,
    int ErrorCount,
    TimeSpan Elapsed);
