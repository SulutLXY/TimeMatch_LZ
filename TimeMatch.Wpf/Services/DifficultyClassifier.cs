using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TimeMatch.Wpf.Models;

namespace TimeMatch.Wpf.Services;

public class DifficultyClassifier
{
    private const string DefaultApiUrl = "https://api.deepseek.com/v1/chat/completions";
    private const string DefaultModel = "deepseek-v4-flash";
    private const int BatchSize = 100;

    private readonly HttpClient _httpClient;
    private readonly string _apiKey;
    private readonly string _apiUrl;
    private readonly string _model;

    public DifficultyClassifier(string apiKey, string? apiUrl = null, string? model = null)
    {
        _apiKey = apiKey;
        _apiUrl = apiUrl ?? DefaultApiUrl;
        _model = model ?? DefaultModel;
        _httpClient = new HttpClient();
        _httpClient.Timeout = TimeSpan.FromSeconds(120);
        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
    }

    public async Task ClassifyAsync(
        List<MatchResult> rows,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (rows.Count == 0)
            return;

        foreach (var row in rows)
        {
            if (string.IsNullOrWhiteSpace(row.RequirementText))
                row.DifficultyLevel = "L5";
        }

        var needLlm = rows
            .Select((r, i) => (Index: i, Row: r))
            .Where(x => !string.IsNullOrWhiteSpace(x.Row.RequirementText))
            .ToList();

        if (needLlm.Count == 0)
            return;

        if (string.IsNullOrWhiteSpace(_apiKey))
        {
            ApplyFallback(needLlm);
            return;
        }

        try
        {
            var totalBatches = (int)Math.Ceiling(needLlm.Count / (double)BatchSize);
            for (int i = 0; i < needLlm.Count; i += BatchSize)
            {
                var batch = needLlm.Skip(i).Take(BatchSize).ToList();
                var results = await ClassifyBatchAsync(batch, cancellationToken);
                ApplyResults(results, batch);
                progress?.Report((i / BatchSize + 1.0) / totalBatches);
            }
        }
        catch (Exception)
        {
            ApplyFallback(needLlm);
        }
    }

    private void ApplyFallback(List<(int Index, MatchResult Row)> rows)
    {
        foreach (var (_, row) in rows)
        {
            if (IsValidLevel(row.DifficultyLevel))
            {
                // 保留原表格中已配置的等级
            }
            else
            {
                row.DifficultyLevel = "L5";
            }
        }
    }

    private void ApplyResults(List<(int Index, string Level)> results, List<(int Index, MatchResult Row)> batch)
    {
        var rowMap = batch.ToDictionary(x => x.Index, x => x.Row);
        foreach (var (index, level) in results)
        {
            if (rowMap.TryGetValue(index, out var row) && IsValidLevel(level))
            {
                row.DifficultyLevel = level;
            }
        }
    }

    private static bool IsValidLevel(string level)
    {
        return level == "L1" || level == "L2" || level == "L3" || level == "L4" || level == "L5";
    }

    private async Task<List<(int Index, string Level)>> ClassifyBatchAsync(
        List<(int Index, MatchResult Row)> batch,
        CancellationToken cancellationToken)
    {
        var items = batch.Select(x => (x.Index, Text: x.Row.RequirementText.Trim())).ToList();
        if (items.Count == 0)
            return new List<(int, string)>();

        var prompt = BuildPrompt(items);
        var requestBody = new
        {
            model = _model,
            messages = new[]
            {
                new { role = "system", content = "你是影视特效制作难度评估专家。输出必须是合法的表格格式。" },
                new { role = "user", content = prompt }
            },
            temperature = 0.3,
            max_tokens = 8000
        };

        var json = JsonSerializer.Serialize(requestBody);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");

        try
        {
            var response = await _httpClient.PostAsync(_apiUrl, content, cancellationToken);
            response.EnsureSuccessStatusCode();

            var responseJson = await response.Content.ReadAsStringAsync(cancellationToken);
            var responseObj = JsonSerializer.Deserialize<JsonElement>(responseJson);

            var aiContent = responseObj
                .GetProperty("choices")[0]
                .GetProperty("message")
                .GetProperty("content")
                .GetString() ?? string.Empty;

            return ParseBatchResult(aiContent, items);
        }
        catch (Exception)
        {
            return items.Select(item => (item.Index, "L5")).ToList();
        }
    }

    private string BuildPrompt(List<(int Index, string Text)> items)
    {
        var itemsStr = string.Join("\n", items.Select(i => $"{i.Index} | {i.Text.Replace("\n", " ")}"));

        return "请根据以下影视分镜修改需求，判断每个需求的制作难度等级，只输出 L1 / L2 / L3 / L4 之一。\n\n" +
            "【L1】单特效、固定镜头、无高速模糊动作、特效无复制动画节奏表现。\n" +
            "例如：眼睛冒光、持续散发黑气、手中汇集能量、一道光化作人形。\n\n" +
            "【L2】单一主体对象的多镜头切换、多个混合特效、需要多关键词出图控制特效。\n" +
            "例如：角色运功身后缓慢出现法相、角色受到法术击中后快速化作特效消散、身上冒着黑气手中的刀砍出进芒。\n\n" +
            "【L3】多角色主体对抗、多镜头切换、多个混合特效、有严格的时间卡点和效果表现需求、或高速表现原视频难以捕捉动态。\n" +
            "例如：二人同时祭出法相对招、能量护罩中主角二人相依护罩外魔气滔天BOSS缓缓凝实出现、画面中甲乙丙三人忽然祭出法器砸在主角的护罩光幕上。\n\n" +
            "【L4】相较于L3更复杂，高速动态下加L3级别特效，同时需要替换背景环境气氛氛围等。\n\n" +
            "【输出格式】（每行对应一个输入行）：\n" +
            "行号 | 难度等级 | 判断理由\n\n" +
            "注意：\n" +
            "1. 只返回表格，不要其他解释。\n" +
            "2. 输出必须包含输入中的所有行号。\n" +
            "3. 难度等级只能是 L1 / L2 / L3 / L4 之一。\n\n" +
            $"输入格式（行号 | 需求文本）：\n{itemsStr}";
    }

    private List<(int Index, string Level)> ParseBatchResult(string content, List<(int Index, string Text)> items)
    {
        var results = new List<(int, string)>();
        var lines = content.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            if (string.IsNullOrEmpty(trimmed))
                continue;
            if (trimmed.StartsWith("---") || trimmed.StartsWith("行号") || trimmed.StartsWith("| 行号"))
                continue;

            var parts = trimmed.Split(new[] { '|', '\t' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Trim())
                .ToList();

            if (parts.Count < 2)
            {
                parts = trimmed.Split(new[] { ' ', '\u3000' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(p => p.Trim())
                    .ToList();
            }

            if (parts.Count < 2)
                continue;

            var indexStr = new string(parts[0].Where(char.IsDigit).ToArray());
            if (!int.TryParse(indexStr, out var index))
                continue;

            var level = parts[1].ToUpperInvariant();
            if (!IsValidLevel(level))
                continue;

            results.Add((index, level));
        }

        var returnedIndices = results.Select(r => r.Item1).ToHashSet();
        foreach (var (index, _) in items)
        {
            if (!returnedIndices.Contains(index))
            {
                results.Add((index, "L5"));
            }
        }

        return results;
    }
}
