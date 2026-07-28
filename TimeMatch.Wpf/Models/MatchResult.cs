namespace TimeMatch.Wpf.Models;

public class MatchResult
{
    public string FileName { get; set; } = string.Empty;
    public string RelativePath { get; set; } = string.Empty;
    public string RequirementText { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string CategoryLevel { get; set; } = string.Empty;
    public double Confidence { get; set; }
    public string ClassificationReason { get; set; } = string.Empty;
    public string DifficultyLevel { get; set; } = string.Empty;
    public string EffectPrompt { get; set; } = string.Empty;
    public string Priority { get; set; } = string.Empty;
    public string Background { get; set; } = string.Empty;
    public string Note { get; set; } = string.Empty;
    public string Owner { get; set; } = string.Empty;
    public string Progress { get; set; } = string.Empty;
    public double? ActualDuration { get; set; }
    public string FormattedDuration { get; set; } = string.Empty;
    public double? CorrectedDuration { get; set; }
    public double? TableDuration { get; set; }
    public string DurationCheck { get; set; } = string.Empty;
    public string SourceTag { get; set; } = string.Empty;
    public string ReadStatus { get; set; } = string.Empty;
    public bool Below2Seconds { get; set; }
    public bool Below4Seconds { get; set; }

    // 保留原始表格中的额外列
    public Dictionary<string, object?> ExtraColumns { get; set; } = new();
}
