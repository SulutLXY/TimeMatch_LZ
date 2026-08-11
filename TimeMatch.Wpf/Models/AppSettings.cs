namespace TimeMatch.Wpf.Models;

public class AppSettings
{
    // TimeMatch 核心配置
    public string SourceFolderPath { get; set; } = string.Empty;
    public string TableFilePath { get; set; } = string.Empty;
    public string OutputFolderPath { get; set; } = string.Empty;
    public string DeepSeekApiKey { get; set; } = string.Empty;
    public Platform Platform { get; set; } = Platform.DeepSeek;
    public ProcessingMode LastMode { get; set; } = ProcessingMode.VideoAndTable;

    // VideoOut 配置
    public string VideoOutputSourcePath { get; set; } = string.Empty;
    public string VideoOutputOutputPath { get; set; } = string.Empty;
    public string LastWatermarkPath { get; set; } = string.Empty;
    public WatermarkConfig WatermarkConfig { get; set; } = new();
    public ProcessingOptions VideoOutputOptions { get; set; } = new();

    // Merge / Split 配置
    public string MergeOutputVideoPath { get; set; } = string.Empty;
    public string MergeTableOutputPath { get; set; } = string.Empty;
    public string SplitMergedVideoPath { get; set; } = string.Empty;
    public string SplitTablePath { get; set; } = string.Empty;
}
