namespace TimeMatch.Wpf.Models;

public class ClassificationResult
{
    public int RowNumber { get; set; }
    public string Category { get; set; } = string.Empty;
    public double Confidence { get; set; }
    public string Reasoning { get; set; } = string.Empty;
}
