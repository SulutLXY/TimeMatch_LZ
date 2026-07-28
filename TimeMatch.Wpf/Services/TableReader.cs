using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using OfficeOpenXml;
using TimeMatch.Wpf.Models;

namespace TimeMatch.Wpf.Services;

public class ColumnMapper
{
    public Dictionary<string, string> Mapping { get; } = new();
    public List<string> OriginalHeaders { get; set; } = new();
    public List<string> ExtraColumns { get; set; } = new();

    public string? GetValue(Dictionary<string, object?> row, string standardField)
    {
        if (!Mapping.TryGetValue(standardField, out var actualColumn))
            return null;
        return row.TryGetValue(actualColumn, out var value) ? value?.ToString() : null;
    }
}

public static class TableReader
{
    private static readonly Dictionary<string, string[]> ColumnAliases = new()
    {
        ["video_id"] = new[] { "原视频序号", "原始视频编号", "视频编号", "素材序号", "视频序号", "镜头编号", "镜头号", "文件名", "视频名称" },
        ["requirement"] = new[] { "修改要求", "特效描述", "需求描述", "修改内容", "制作要求", "需求说明" },
        ["duration"] = new[] { "原始时长", "时长", "视频时长", "长度", "时间长度" },
        ["priority"] = new[] { "优先级", "优先", "重要程度" },
        ["background"] = new[] { "背景处理", "背景", "背景要求" },
        ["note"] = new[] { "备注", "说明", "注释", "附注" },
        ["owner"] = new[] { "负责人", "责任人", "执行人" },
        ["progress"] = new[] { "当前进度", "进度", "完成进度" },
        ["difficulty"] = new[] { "难度等级", "难度", "特效难度", "制作难度" }
    };

    public static (List<TableRow> Rows, ColumnMapper Mapper) Read(string filePath)
    {
        var extension = Path.GetExtension(filePath).ToLowerInvariant();
        return extension switch
        {
            ".xlsx" or ".xls" => ReadExcel(filePath),
            ".csv" => ReadCsv(filePath),
            _ => throw new NotSupportedException($"不支持的文件格式: {extension}")
        };
    }

    private static (List<TableRow> Rows, ColumnMapper Mapper) ReadExcel(string filePath)
    {
        using var package = new ExcelPackage(new FileInfo(filePath));
        var worksheet = package.Workbook.Worksheets[0];
        if (worksheet == null)
            throw new InvalidOperationException("Excel 文件没有工作表");

        var headers = new List<string>();
        int colCount = worksheet.Dimension?.Columns ?? 0;
        for (int col = 1; col <= colCount; col++)
        {
            var val = worksheet.Cells[1, col].Value?.ToString()?.Trim();
            headers.Add(string.IsNullOrEmpty(val) ? $"Col_{col}" : val);
        }

        var mapper = BuildMapper(headers);
        var rows = new List<TableRow>();
        int rowCount = worksheet.Dimension?.Rows ?? 0;

        for (int rowIdx = 2; rowIdx <= rowCount; rowIdx++)
        {
            var rowData = new Dictionary<string, object?>();
            for (int col = 1; col <= colCount; col++)
            {
                rowData[headers[col - 1]] = worksheet.Cells[rowIdx, col].Value;
            }
            rows.Add(BuildTableRow(rowData, mapper, rowIdx));
        }

        return (rows, mapper);
    }

    private static (List<TableRow> Rows, ColumnMapper Mapper) ReadCsv(string filePath)
    {
        var lines = File.ReadAllLines(filePath);
        if (lines.Length == 0)
            throw new InvalidOperationException("CSV 文件为空");

        // 处理 BOM
        var firstLine = lines[0].TrimStart('\uFEFF');
        var headers = ParseCsvLine(firstLine);

        var mapper = BuildMapper(headers);
        var rows = new List<TableRow>();

        for (int rowIdx = 1; rowIdx < lines.Length; rowIdx++)
        {
            if (string.IsNullOrWhiteSpace(lines[rowIdx]))
                continue;

            var values = ParseCsvLine(lines[rowIdx]);
            var rowData = new Dictionary<string, object?>();
            for (int col = 0; col < headers.Count; col++)
            {
                rowData[headers[col]] = col < values.Count ? values[col] : null;
            }
            rows.Add(BuildTableRow(rowData, mapper, rowIdx + 1));
        }

        return (rows, mapper);
    }

    private static ColumnMapper BuildMapper(List<string> headers)
    {
        var mapper = new ColumnMapper { OriginalHeaders = headers };
        var normalizedHeaders = headers.Select(NormalizeText).ToList();

        foreach (var (standardField, aliases) in ColumnAliases)
        {
            string? matched = null;

            // 1. 完全匹配
            foreach (var alias in aliases)
            {
                var normAlias = NormalizeText(alias);
                for (int i = 0; i < normalizedHeaders.Count; i++)
                {
                    if (normalizedHeaders[i] == normAlias)
                    {
                        matched = headers[i];
                        break;
                    }
                }
                if (matched != null) break;
            }

            // 2. 包含匹配
            if (matched == null)
            {
                foreach (var alias in aliases)
                {
                    var normAlias = NormalizeText(alias);
                    for (int i = 0; i < normalizedHeaders.Count; i++)
                    {
                        if (normalizedHeaders[i].Contains(normAlias) || normAlias.Contains(normalizedHeaders[i]))
                        {
                            matched = headers[i];
                            break;
                        }
                    }
                    if (matched != null) break;
                }
            }

            if (matched != null)
            {
                mapper.Mapping[standardField] = matched;
            }
        }

        // 额外列：未被映射的原始列
        mapper.ExtraColumns = headers
            .Where(h => !mapper.Mapping.Values.Contains(h))
            .ToList();

        return mapper;
    }

    private static TableRow BuildTableRow(Dictionary<string, object?> rowData, ColumnMapper mapper, int excelRowNumber)
    {
        var row = new TableRow
        {
            ExcelRowNumber = excelRowNumber,
            RawData = rowData,
            VideoId = mapper.GetValue(rowData, "video_id") ?? string.Empty,
            Duration = ParseDuration(mapper.GetValue(rowData, "duration")),
            Priority = mapper.GetValue(rowData, "priority") ?? string.Empty,
            Background = mapper.GetValue(rowData, "background") ?? string.Empty,
            Note = mapper.GetValue(rowData, "note") ?? string.Empty,
            Owner = mapper.GetValue(rowData, "owner") ?? string.Empty,
            Progress = mapper.GetValue(rowData, "progress") ?? string.Empty,
            DifficultyLevel = NormalizeDifficulty(mapper.GetValue(rowData, "difficulty") ?? string.Empty)
        };

        row.RequirementText = MergeRequirementText(rowData, mapper);
        return row;
    }

    private static string MergeRequirementText(Dictionary<string, object?> rowData, ColumnMapper mapper)
    {
        var parts = new List<string>();

        // 先找描述列
        foreach (var (key, value) in rowData)
        {
            if (value != null && key.Contains("描述") && !parts.Contains(value.ToString()!))
            {
                parts.Add(value.ToString()!.Trim());
            }
        }

        // 再找标准需求列
        var requirement = mapper.GetValue(rowData, "requirement");
        if (!string.IsNullOrEmpty(requirement) && !parts.Contains(requirement))
        {
            parts.Add(requirement.Trim());
        }

        return string.Join("\n", parts);
    }

    private static string NormalizeDifficulty(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var text = value.Trim().ToUpperInvariant();
        var chineseDigits = new Dictionary<char, int>
        {
            ['一'] = 1, ['二'] = 2, ['三'] = 3, ['四'] = 4, ['五'] = 5
        };

        for (int i = 0; i < text.Length; i++)
        {
            if (i + 1 < text.Length && text[i] == 'L' && char.IsDigit(text[i + 1]))
            {
                var digit = text[i + 1] - '0';
                if (digit >= 1 && digit <= 5)
                    return $"L{digit}";
            }
            if (char.IsDigit(text[i]))
            {
                var digit = text[i] - '0';
                if (digit >= 1 && digit <= 5)
                    return $"L{digit}";
            }
            if (chineseDigits.TryGetValue(text[i], out var cnDigit))
            {
                return $"L{cnDigit}";
            }
        }

        return string.Empty;
    }

    public static double? ParseDuration(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        try
        {
            var text = value.Trim().ToLowerInvariant()
                .Replace("秒", "")
                .Replace("s", "")
                .Replace(" ", "");

            if (double.TryParse(text, out var result))
                return DurationRounding.Round(result);
        }
        catch { }

        return null;
    }

    private static string NormalizeText(string text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        text = Regex.Replace(text, @"[（(].*?[）)]", "");
        text = Regex.Replace(text, @"\s+", "");
        return text.ToLowerInvariant();
    }

    private static List<string> ParseCsvLine(string line)
    {
        var result = new List<string>();
        bool inQuotes = false;
        var current = new System.Text.StringBuilder();

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];

            if (c == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }
            }
            else if (c == ',' && !inQuotes)
            {
                result.Add(current.ToString().Trim());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }

        result.Add(current.ToString().Trim());
        return result;
    }
}
