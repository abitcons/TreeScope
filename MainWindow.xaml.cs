using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using TreeScope.Models;
using TreeScope.Services;
using Forms = System.Windows.Forms;

namespace TreeScope;

public partial class MainWindow : Window, System.ComponentModel.INotifyPropertyChanged
{
    private readonly DiskScanner _scanner = new();
    private CancellationTokenSource? _scanCancellation;
    private DriveOption? _selectedDrive;
    private DiskItem? _rootNode;
    private string _selectedPath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private string _statusText = "Choose a drive or folder, then scan.";
    private string _elapsedText = "--";
    private bool _isScanning;
    private bool _showFilesInTree;
    private long _totalBytes;
    private int _fileCount;
    private int _folderCount;
    private int _errorCount;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = this;
    }

    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<DriveOption> Drives { get; } = [];
    public ObservableCollection<DiskItem> RootItems { get; } = [];
    public ObservableCollection<ExtensionStat> ExtensionStats { get; } = [];
    public ObservableCollection<DiskItem> LargestFiles { get; } = [];

    public DriveOption? SelectedDrive
    {
        get => _selectedDrive;
        set => SetProperty(ref _selectedDrive, value);
    }

    public DiskItem? RootNode
    {
        get => _rootNode;
        set => SetProperty(ref _rootNode, value);
    }

    public string SelectedPath
    {
        get => _selectedPath;
        set => SetProperty(ref _selectedPath, value);
    }

    public string StatusText
    {
        get => _statusText;
        set => SetProperty(ref _statusText, value);
    }

    public bool IsScanning
    {
        get => _isScanning;
        set => SetProperty(ref _isScanning, value);
    }

    public bool ShowFilesInTree
    {
        get => _showFilesInTree;
        set => SetProperty(ref _showFilesInTree, value);
    }

    public string TotalSizeText => SizeFormatter.Format(_totalBytes);
    public string FileCountText => _fileCount.ToString("n0");
    public string FolderCountText => _folderCount.ToString("n0");
    public string ErrorCountText => _errorCount.ToString("n0");

    public string ElapsedText
    {
        get => _elapsedText;
        set => SetProperty(ref _elapsedText, value);
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        LoadDrives();
    }

    private void LoadDrives()
    {
        Drives.Clear();
        foreach (var drive in DriveInfo.GetDrives().Where(drive => drive.IsReady))
        {
            Drives.Add(new DriveOption(drive));
        }

        SelectedDrive = Drives.FirstOrDefault(drive =>
            SelectedPath.StartsWith(drive.RootPath, StringComparison.OrdinalIgnoreCase));
    }

    private void DriveSelector_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (SelectedDrive is not null && !IsScanning)
        {
            SelectedPath = SelectedDrive.RootPath;
        }
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new Forms.FolderBrowserDialog
        {
            Description = "Select a folder to analyze",
            UseDescriptionForTitle = true,
            SelectedPath = Directory.Exists(SelectedPath)
                ? SelectedPath
                : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        };

        if (dialog.ShowDialog() == Forms.DialogResult.OK)
        {
            SelectedPath = dialog.SelectedPath;
            SelectedDrive = Drives.FirstOrDefault(drive =>
                SelectedPath.StartsWith(drive.RootPath, StringComparison.OrdinalIgnoreCase));
        }
    }

    private async void Scan_Click(object sender, RoutedEventArgs e)
    {
        await StartScanAsync();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        _scanCancellation?.Cancel();
        StatusText = "Cancelling scan...";
    }

    private async Task StartScanAsync()
    {
        if (IsScanning)
        {
            return;
        }

        var path = SelectedPath.Trim();
        if (!Directory.Exists(path))
        {
            StatusText = "The selected path does not exist.";
            return;
        }

        ResetResults();
        IsScanning = true;
        _scanCancellation = new CancellationTokenSource();
        StatusText = $"Scanning {path}";

        try
        {
            var result = await _scanner.ScanAsync(
                path,
                ShowFilesInTree,
                progress => Dispatcher.BeginInvoke(() =>
                {
                    _totalBytes = progress.BytesScanned;
                    _fileCount = progress.FilesFound;
                    _folderCount = progress.DirectoriesScanned;
                    RaiseMetricChanges();
                    
                    // Display partial tree as it's being built
                    if (progress.PartialRoot is not null)
                    {
                        if (RootNode is null)
                        {
                            RootNode = progress.PartialRoot;
                            RootItems.Add(RootNode);
                        }
                        else
                        {
                            RootNode = progress.PartialRoot;
                            if (RootItems.Count > 0)
                            {
                                RootItems[0] = RootNode;
                            }
                        }
                    }
                    
                    StatusText = $"Scanning {progress.CurrentPath}";
                }),
                _scanCancellation.Token);

            ApplyResult(result);
            StatusText = $"Finished scanning {path}";
        }
        catch (OperationCanceledException)
        {
            StatusText = "Scan cancelled.";
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            StatusText = ex.Message;
        }
        finally
        {
            _scanCancellation.Dispose();
            _scanCancellation = null;
            IsScanning = false;
        }
    }

    private void ResetResults()
    {
        RootItems.Clear();
        ExtensionStats.Clear();
        LargestFiles.Clear();
        RootNode = null;
        _totalBytes = 0;
        _fileCount = 0;
        _folderCount = 0;
        _errorCount = 0;
        ElapsedText = "--";
        RaiseMetricChanges();
    }

    private void ApplyResult(ScanResult result)
    {
        RootNode = result.Root;
        RootItems.Add(result.Root);

        foreach (var extension in result.ExtensionStats)
        {
            ExtensionStats.Add(extension);
        }

        foreach (var file in result.LargestFiles)
        {
            LargestFiles.Add(file);
        }

        _totalBytes = result.Root.SizeBytes;
        _fileCount = result.Root.FileCount;
        _folderCount = result.Root.FolderCount + 1;
        _errorCount = result.ErrorCount;
        ElapsedText = FormatElapsed(result.Elapsed);
        RaiseMetricChanges();
    }

    private static string FormatElapsed(TimeSpan elapsed)
    {
        return elapsed.TotalMinutes >= 1 ? $"{elapsed.TotalMinutes:0.0} min" : $"{elapsed.TotalSeconds:0.0} sec";
    }

    private void RaiseMetricChanges()
    {
        OnPropertyChanged(nameof(TotalSizeText));
        OnPropertyChanged(nameof(FileCountText));
        OnPropertyChanged(nameof(FolderCountText));
        OnPropertyChanged(nameof(ErrorCountText));
    }

    private bool SetProperty<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(propertyName));
    }
}
