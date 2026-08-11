namespace TimeMatch.Wpf.Models;

/// <summary>
/// 视频合并/拆分记录表中的一行。
/// </summary>
public class ClipRecord
{
    public int Index { get; set; }
    public string OriginalFilename { get; set; } = string.Empty;
    public double StartTime { get; set; }
    public double EndTime { get; set; }
    public double Duration => EndTime - StartTime;
    public double OriginalDuration { get; set; }
    public string OriginalResolution { get; set; } = string.Empty;
    public double OriginalFps { get; set; }
    public string TargetResolution { get; set; } = string.Empty;
    public double TargetFps { get; set; }
}
