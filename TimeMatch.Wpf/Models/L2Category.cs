namespace TimeMatch.Wpf.Models;

public class L2Category
{
    public string Name { get; set; } = string.Empty;
    public List<string> Keywords { get; set; } = new();
    public string Description { get; set; } = string.Empty;

    public string KeywordsText => string.Join(", ", Keywords);
}
