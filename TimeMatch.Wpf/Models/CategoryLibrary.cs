using System.Collections.Generic;

namespace TimeMatch.Wpf.Models;

public class L1Rule
{
    public string Name { get; set; } = string.Empty;
    public List<string> Keywords { get; set; } = new();
    public string EffectPrompt { get; set; } = string.Empty;
}

public class L2Category
{
    public string Name { get; set; } = string.Empty;
    public List<string> PromptPhrases { get; set; } = new();
    public string EffectPrompt { get; set; } = string.Empty;
}

public class CategoryLibrary
{
    public List<L1Rule> L1Rules { get; set; } = new();
    public List<L2Category> L2Categories { get; set; } = new();
}
