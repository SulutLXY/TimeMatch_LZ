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

public class DeepSeekClient
{
    private const string DefaultApiUrl = "https://api.deepseek.com/v1/chat/completions";
    private const string DefaultModel = "deepseek-v4-flash";
    private const int BatchSize = 100;

    private readonly HttpClient _httpClient;
    private readonly string _apiKey;
    private readonly string _apiUrl;
    private readonly string _model;
    private readonly CategoryLibrary _categoryLibrary;

    public DeepSeekClient(string apiKey, CategoryLibrary? categoryLibrary = null, string? apiUrl = null, string? model = null)
    {
        _apiKey = apiKey;
        _apiUrl = apiUrl ?? DefaultApiUrl;
        _model = model ?? DefaultModel;
        _categoryLibrary = categoryLibrary ?? new CategoryLibrary();
        _httpClient = new HttpClient();
        _httpClient.Timeout = TimeSpan.FromSeconds(120);
        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
    }

    public async Task<List<ClassificationResult>> ClassifyBatchAsync(
        List<(int RowNumber, string Text)> items,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var results = new List<ClassificationResult>();
        int totalBatches = (int)Math.Ceiling(items.Count / (double)BatchSize);

        for (int i = 0; i < items.Count; i += BatchSize)
        {
            var batch = items.Skip(i).Take(BatchSize).ToList();
            var batchResults = await ClassifyOneBatchAsync(batch, cancellationToken);

            // 补分类漏行
            for (int attempt = 0; attempt < 3; attempt++)
            {
                var returnedRows = batchResults.Select(r => r.RowNumber).ToHashSet();
                var missing = batch.Where(b => !returnedRows.Contains(b.RowNumber)).ToList();
                if (missing.Count == 0)
                    break;

                var missingResults = await ClassifyOneBatchAsync(missing, cancellationToken);
                batchResults.AddRange(missingResults);
            }

            results.AddRange(batchResults);
            progress?.Report((i / BatchSize + 1.0) / totalBatches);
        }

        return results;
    }

    private async Task<List<ClassificationResult>> ClassifyOneBatchAsync(
        List<(int RowNumber, string Text)> items,
        CancellationToken cancellationToken)
    {
        if (items.Count == 0)
            return new List<ClassificationResult>();

        var prompt = BuildPrompt(items);

        var requestBody = new
        {
            model = _model,
            messages = new[]
            {
                new { role = "system", content = "你是一个专业的影视分镜需求分类助手。输出必须是合法的表格格式。" },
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
        catch (Exception ex)
        {
            return items.Select(item => new ClassificationResult
            {
                RowNumber = item.RowNumber,
                Category = "其他",
                Confidence = 0,
                Reasoning = $"API 调用失败: {ex.Message}"
            }).ToList();
        }
    }

    private string BuildPrompt(List<(int RowNumber, string Text)> items)
    {
        var itemsStr = string.Join("\n", items.Select(i =>
            $"{i.RowNumber} | {i.Text.Replace("\n", " ")}"));

        var l1Text = BuildL1Text();
        var l2Text = BuildL2Text();

        return $"你是一个影视分镜需求分类专家。请为以下分镜修改表中的每一行需求，按“主体 + 动作”的方式给出一个具体可制作的分类名称。\n\n" +
            "【程序侧强制分类（L1）】\n" +
            "以下分类由程序根据关键词强制匹配，你无需再判断，但可作为参考：\n" +
            $"{l1Text}\n\n" +
            "【L2 分类库】\n" +
            "以下分类由配置库存储。请优先使用这些分类名称；提示词短句仅为参考示例，帮助你理解该类型的边界，如果需求语义上符合该类型，即使表述不同也请归入该 L2 分类。\n" +
            $"{l2Text}\n\n" +
            "【L3 自由分类】\n" +
            "如果需求无法匹配任何 L1 或 L2 分类，请自创一个符合“主体+动作”格式的分类名称。自创分类可能被程序低频归并。\n\n" +
            "【分类要求】：\n" +
            "1. 对每个需求提取三个要素：\n" +
            "   - 主体（什么）：光球、光束、气流、气浪、剑气、锁链、法术、火焰、水花、烟雾、眼睛、能量、背景 等\n" +
            "   - 动作/形态（怎么样）：飞入、爆发、扩散、凝聚、缠绕、闪烁、持续、冲击、爆炸、喷射、环绕、修改、汇集 等\n" +
            "   - 效果/颜色（效果如何）：金色、黑红、透明、大面积、小范围、虚影、闪光 等\n\n" +
            "2. 分类名称格式：{主体}{动作}\n" +
            "   分类名只保留主体和动作，不要包含颜色、位置、效果等修饰词。\n" +
            "   例如：\n" +
            "   - “男主身上爆发金色气流” → “气流爆发”\n" +
            "   - “光球从画左飞入身体” → “光球飞入”\n" +
            "   - “黑红气浪从洞府扩散” → “气浪扩散”\n" +
            "   - “锁链缠绕链接身体” → “锁链缠绕”\n" +
            "   - “手中金色气流聚成光球” → “气流聚球”\n" +
            "   - “眼睛发出红光” → “眼睛发光”\n" +
            "   - “众人能量汇集到老人手中” → “能量汇集”\n" +
            "   - “背景改为灵气空间” → “背景修改”\n" +
            "   - “光化人形” → “光变人形”\n\n" +
            "3. 分类名称必须具体到一个特效制作单元，禁止使用“真气/能量”、“光效”、“武器特效”、“烟雾/尘埃”这种大分类。\n\n" +
            "4. 如果无法判断主体和动作，或需求过于模糊，直接填 “其他”。\n" +
            "5. 不要返回 “其他-xxx” 这种形式。\n\n" +
            $"输入格式（行号 | 需求文本）：\n{itemsStr}\n\n" +
            "请用以下表格格式返回，每行对应一个输入行：\n" +
            "行号 | 分类 | 置信度(0-1) | 判断理由\n\n" +
            "注意：\n" +
            "1. 只返回表格，不要其他解释。\n" +
            "2. 输出必须包含输入中的所有行号。\n" +
            "3. 分类名称必须具体到可制作层面，优先采用“{颜色/效果}{主体}{动作}”或“{主体}{动作}”的格式。";
    }

    private string BuildL1Text()
    {
        if (_categoryLibrary.L1Rules.Count == 0)
            return "（未配置 L1 规则）";

        var lines = new List<string>();
        for (int i = 0; i < _categoryLibrary.L1Rules.Count; i++)
        {
            var r = _categoryLibrary.L1Rules[i];
            var keywords = r.Keywords.Count > 0 ? string.Join(", ", r.Keywords) : string.Empty;
            lines.Add($"{i + 1}. {r.Name}（关键词：{keywords}）");
        }

        return string.Join("\n", lines);
    }

    private string BuildL2Text()
    {
        if (_categoryLibrary.L2Categories.Count == 0)
            return "（未配置 L2 分类库，请自行判断合适的分类）";

        var lines = new List<string>();
        for (int i = 0; i < _categoryLibrary.L2Categories.Count; i++)
        {
            var c = _categoryLibrary.L2Categories[i];
            var phrases = c.PromptPhrases.Count > 0 ? string.Join(" / ", c.PromptPhrases) : string.Empty;
            lines.Add($"{i + 1}. {c.Name}（参考：{phrases}）");
        }

        return string.Join("\n", lines);
    }

    private List<ClassificationResult> ParseBatchResult(string content, List<(int RowNumber, string Text)> items)
    {
        var results = new List<ClassificationResult>();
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

            var rowNumStr = new string(parts[0].Where(char.IsDigit).ToArray());
            if (!int.TryParse(rowNumStr, out var rowNumber))
                continue;

            var category = parts[1];
            var confidence = 0.6;
            var reasoning = "AI 批量分类";

            if (parts.Count >= 3 && double.TryParse(parts[2], out var conf))
            {
                confidence = conf;
            }

            if (parts.Count >= 4)
            {
                reasoning = parts[3];
            }

            results.Add(new ClassificationResult
            {
                RowNumber = rowNumber,
                Category = category,
                Confidence = confidence,
                Reasoning = reasoning
            });
        }

        // 补充漏行
        var returnedRows = results.Select(r => r.RowNumber).ToHashSet();
        foreach (var (rowNumber, _) in items)
        {
            if (!returnedRows.Contains(rowNumber))
            {
                results.Add(new ClassificationResult
                {
                    RowNumber = rowNumber,
                    Category = "其他",
                    Confidence = 0,
                    Reasoning = "AI 未返回该行结果"
                });
            }
        }

        return results;
    }
}
