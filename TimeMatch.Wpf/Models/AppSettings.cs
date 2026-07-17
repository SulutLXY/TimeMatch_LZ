namespace TimeMatch.Wpf.Models;

public class AppSettings
{
    public string SourceFolderPath { get; set; } = string.Empty;
    public string TableFilePath { get; set; } = string.Empty;
    public string L2CategoryTablePath { get; set; } = string.Empty;
    public string OutputFolderPath { get; set; } = string.Empty;
    public string DeepSeekApiKey { get; set; } = string.Empty;
    public ProcessingMode LastMode { get; set; } = ProcessingMode.VideoAndTable;
}
