using System;
using System.Collections.Generic;
using System.Linq;

namespace TimeMatch.Wpf.Services;

public static class NgramFilter
{
    public static (List<(int RowNumber, string Text)> Related, List<int> UnrelatedIndices) Filter(
        List<(int RowNumber, string Text, int RowIndex)> items)
    {
        if (items.Count == 0)
            return (new List<(int, string)>(), new List<int>());

        var ngramToRows = new Dictionary<string, HashSet<int>>();

        foreach (var (rowNumber, text, rowIndex) in items)
        {
            var ngrams = Extract4Grams(text);
            foreach (var ngram in ngrams)
            {
                if (!ngramToRows.TryGetValue(ngram, out var set))
                {
                    set = new HashSet<int>();
                    ngramToRows[ngram] = set;
                }
                set.Add(rowIndex);
            }
        }

        var frequentNgrams = new HashSet<string>(
            ngramToRows.Where(kv => kv.Value.Count >= 3).Select(kv => kv.Key));

        if (frequentNgrams.Count == 0)
        {
            return (new List<(int, string)>(), items.Select(i => i.RowIndex).ToList());
        }

        var related = new List<(int RowNumber, string Text)>();
        var unrelated = new List<int>();

        foreach (var (rowNumber, text, rowIndex) in items)
        {
            var ngrams = Extract4Grams(text);
            if (ngrams.Any(n => frequentNgrams.Contains(n)))
            {
                related.Add((rowNumber, text));
            }
            else
            {
                unrelated.Add(rowIndex);
            }
        }

        return (related, unrelated);
    }

    private static HashSet<string> Extract4Grams(string text)
    {
        var cleaned = new string(text.Where(char.IsLetterOrDigit).ToArray());
        if (cleaned.Length < 4)
            return new HashSet<string>();

        var result = new HashSet<string>();
        for (int i = 0; i <= cleaned.Length - 4; i++)
        {
            result.Add(cleaned.Substring(i, 4));
        }

        return result;
    }
}
