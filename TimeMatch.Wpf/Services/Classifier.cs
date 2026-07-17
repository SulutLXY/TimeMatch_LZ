using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TimeMatch.Wpf.Models;

namespace TimeMatch.Wpf.Services;

public static class Classifier
{
    private static readonly Dictionary<string, string> ActionSynonyms = new()
    {
        ["化"] = "变",
        ["变人形"] = "变人",
        ["汇聚"] = "汇集",
        ["聚集"] = "汇集",
        ["消散"] = "消散",
        ["散去"] = "消散",
        ["消失"] = "消散",
        ["扩散"] = "扩散",
        ["散开"] = "扩散",
        ["缠绕"] = "缠绕",
        ["环绕"] = "缠绕",
        ["闪烁"] = "闪烁",
        ["闪动"] = "闪烁"
    };

    private static readonly List<string> SynonymKeys = ActionSynonyms.Keys
        .OrderByDescending(k => k.Length)
        .ToList();

    public static async Task ClassifyAsync(
        List<MatchResult> rows,
        string apiKey,
        List<L2Category>? l2Categories = null,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        l2Categories ??= new List<L2Category>();
        if (rows.Count == 0)
            return;

        // 初始化
        foreach (var row in rows)
        {
            row.Category = string.Empty;
            row.CategoryLevel = string.Empty;
            row.Confidence = 0;
            row.ClassificationReason = string.Empty;
        }

        // L1 规则
        var l1MissItems = new List<(int RowNumber, string Text, int RowIndex)>();
        for (int i = 0; i < rows.Count; i++)
        {
            var text = rows[i].RequirementText?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(text))
            {
                rows[i].Category = "其他";
                rows[i].CategoryLevel = "OTHER";
                rows[i].Confidence = 1;
                rows[i].ClassificationReason = "空文本";
                continue;
            }

            var l1Result = RuleEngine.Classify(text);
            if (l1Result != null)
            {
                rows[i].Category = l1Result;
                rows[i].CategoryLevel = "L1";
                rows[i].Confidence = 1;
                rows[i].ClassificationReason = $"命中规则：{l1Result}";
                continue;
            }

            l1MissItems.Add((i + 2, text, i));
        }

        // 程序二次预筛选
        var (relatedItems, unrelatedIndices) = NgramFilter.Filter(l1MissItems);

        foreach (var idx in unrelatedIndices)
        {
            rows[idx].Category = "其他";
            rows[idx].CategoryLevel = "OTHER";
            rows[idx].Confidence = 1;
            rows[idx].ClassificationReason = "程序二次筛选：无关联项";
        }

        // 建立行号 -> 行索引映射
        var rowIndexMap = l1MissItems.ToDictionary(r => r.RowNumber, r => r.RowIndex);

        if (string.IsNullOrWhiteSpace(apiKey) || relatedItems.Count == 0)
        {
            foreach (var (rowNumber, _) in relatedItems)
            {
                if (rowIndexMap.TryGetValue(rowNumber, out var idx))
                {
                    rows[idx].Category = "其他";
                    rows[idx].CategoryLevel = "OTHER";
                    rows[idx].Confidence = 0;
                    rows[idx].ClassificationReason = "无 API Key 配置";
                }
            }
            return;
        }

        // L2 批量 AI 分类
        var client = new DeepSeekClient(apiKey, l2Categories);
        var batchResults = await client.ClassifyBatchAsync(relatedItems, progress, cancellationToken);

        // 同义词标准化
        foreach (var result in batchResults)
        {
            if (!string.IsNullOrEmpty(result.Category) && result.Category != "其他")
            {
                result.Category = NormalizeCategoryName(result.Category);
            }
        }

        // 低频归并（仅对不在 L2 分类库中的分类生效）
        var libraryCategoryNames = l2Categories.Select(c => c.Name).ToHashSet();
        batchResults = MergeLowFrequency(batchResults, libraryCategoryNames);
        foreach (var result in batchResults)
        {
            if (!rowIndexMap.TryGetValue(result.RowNumber, out var idx))
                continue;

            if (!string.IsNullOrEmpty(result.Category) && result.Category != "其他" && result.Confidence >= 0.6)
            {
                rows[idx].Category = result.Category;
                rows[idx].CategoryLevel = "L2";
                rows[idx].Confidence = result.Confidence;
                rows[idx].ClassificationReason = result.Reasoning;
            }
            else
            {
                rows[idx].Category = "其他";
                rows[idx].CategoryLevel = "OTHER";
                rows[idx].Confidence = result.Confidence;
                rows[idx].ClassificationReason = result.Reasoning;
            }
        }
    }

    private static string NormalizeCategoryName(string name)
    {
        foreach (var old in SynonymKeys)
        {
            if (name.Contains(old))
            {
                name = name.Replace(old, ActionSynonyms[old]);
            }
        }
        return name;
    }

    private static List<ClassificationResult> MergeLowFrequency(List<ClassificationResult> results, HashSet<string> libraryCategoryNames)
    {
        var counts = results
            .Where(r => !string.IsNullOrEmpty(r.Category) && r.Category != "其他" && !libraryCategoryNames.Contains(r.Category))
            .GroupBy(r => r.Category)
            .ToDictionary(g => g.Key, g => g.Count());

        var lowFreq = counts.Where(kv => kv.Value < 4).Select(kv => kv.Key).ToHashSet();

        foreach (var result in results)
        {
            if (!string.IsNullOrEmpty(result.Category) && lowFreq.Contains(result.Category))
            {
                var originalCategory = result.Category;
                result.Category = "其他";
                result.Reasoning = $"低频归并：{originalCategory} 仅 {counts.GetValueOrDefault(originalCategory)} 个";
            }
        }

        return results;
    }
}
