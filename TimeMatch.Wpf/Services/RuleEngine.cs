using System;
using System.Linq;
using TimeMatch.Wpf.Models;

namespace TimeMatch.Wpf.Services;

public static class RuleEngine
{
    public static string? Classify(string text, CategoryLibrary library)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        var lower = text.ToLowerInvariant();
        foreach (var rule in library.L1Rules)
        {
            foreach (var keyword in rule.Keywords)
            {
                if (lower.Contains(keyword.ToLowerInvariant()))
                    return rule.Name;
            }
        }

        return null;
    }
}
