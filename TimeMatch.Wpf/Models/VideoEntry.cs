namespace TimeMatch.Wpf.Models;

public class VideoEntry
{
    public string FileName { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public string RelativePath { get; set; } = string.Empty;
    public long FileSize { get; set; }
    public double? DurationSeconds { get; set; }
    public string FormattedDuration { get; set; } = string.Empty;
    public int? Width { get; set; }
    public int? Height { get; set; }
    public string Resolution { get; set; } = string.Empty;
    public string ReadStatus { get; set; } = "正常";
}
