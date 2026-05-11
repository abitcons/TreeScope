using System.Collections.ObjectModel;

namespace TreeScope.Models;

public sealed class DiskItem : ObservableObject
{
    private double _percentOfRoot;

    public string Name { get; init; } = string.Empty;
    public string FullPath { get; init; } = string.Empty;
    public bool IsDirectory { get; init; }
    public long SizeBytes { get; set; }
    public int FileCount { get; set; }
    public int FolderCount { get; set; }
    public DateTime LastWriteTime { get; init; }
    public ObservableCollection<DiskItem> Children { get; init; } = [];

    public double PercentOfRoot
    {
        get => _percentOfRoot;
        set
        {
            if (SetProperty(ref _percentOfRoot, value))
            {
                OnPropertyChanged(nameof(PercentText));
            }
        }
    }

    public string TypeText => IsDirectory ? "Folder" : "File";
    public string SizeText => SizeFormatter.Format(SizeBytes);
    public string PercentText => $"{PercentOfRoot:0.0}%";
    public string CountText => IsDirectory ? $"{FileCount:n0} files" : string.Empty;
}
