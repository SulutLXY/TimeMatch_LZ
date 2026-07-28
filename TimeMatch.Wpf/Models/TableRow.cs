using System.Collections.Generic;

namespace TimeMatch.Wpf.Models;

public class TableRow
{
    public int ExcelRowNumber { get; set; }
    public Dictionary<string, object?> RawData { get; set; } = new();
    public string VideoId { get; set; } = string.Empty;
    public string RequirementText { get; set; } = string.Empty;
    public double? Duration { get; set; }
    public string Priority { get; set; } = string.Empty;
    public string Background { get; set; } = string.Empty;
    public string Note { get; set; } = string.Empty;
    public string Owner { get; set; } = string.Empty;
    public string Progress { get; set; } = string.Empty;
    public string DifficultyLevel { get; set; } = string.Empty;
}
