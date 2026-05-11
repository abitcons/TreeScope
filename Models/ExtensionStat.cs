namespace TreeScope.Models;

public sealed class ExtensionStat : ObservableObject
{
    public string Extension { get; init; } = string.Empty;
    public long SizeBytes { get; init; }
    public int FileCount { get; init; }
    public double PercentOfTotal { get; init; }

    public string SizeText => SizeFormatter.Format(SizeBytes);
    public string PercentText => $"{PercentOfTotal:0.0}%";
}
