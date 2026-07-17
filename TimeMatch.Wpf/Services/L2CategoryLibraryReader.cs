using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OfficeOpenXml;
using TimeMatch.Wpf.Models;

namespace TimeMatch.Wpf.Services;

public static class L2CategoryLibraryReader
{
    private static readonly Dictionary<string, string[]> ColumnAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["name"] = new[] { "分类名称", "分类", "名称", "category", "categoryname" },
        ["keywords"] = new[] { "关键词示例", "关键词", "示例", "keyword", "keywords", "examples" },
        ["description"] = new[] { "描述", "备注", "说明", "description", "note" }
    };

    static L2CategoryLibraryReader()
    {
        ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
    }

    public static List<L2Category> Read(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return new List<L2Category>();

        var extension = Path.GetExtension(filePath).ToLowerInvariant();
        return extension switch
        {
            ".xlsx" or ".xls" => ReadExcel(filePath),
            ".csv" => ReadCsv(filePath),
            _ => new List<L2Category>()
        };
    }

    private static List<L2Category> ReadExcel(string filePath)
    {
        using var package = new ExcelPackage(new FileInfo(filePath));
        var worksheet = package.Workbook.Worksheets[0];
        if (worksheet == null)
            return new List<L2Category>();

        var headers = ReadHeaders(worksheet);
        var columnMap = BuildColumnMap(headers);

        var categories = new List<L2Category>();
        int rowCount = worksheet.Dimension?.Rows ?? 0;

        for (int rowIdx = 2; rowIdx <= rowCount; rowIdx++)
        {
            var category = ReadRow(rowIdx, worksheet, headers, columnMap);
            if (!string.IsNullOrWhiteSpace(category.Name))
                categories.Add(category);
        }

        return categories;
    }

    private static List<L2Category> ReadCsv(string filePath)
    {
        var lines = File.ReadAllLines(filePath);
        if (lines.Length == 0)
            return new List<L2Category>();

        var firstLine = lines[0].TrimStart('\uFEFF');
        var headers = ParseCsvLine(firstLine);
        var columnMap = BuildColumnMap(headers);

        var categories = new List<L2Category>();
        for (int i = 1; i < lines.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i]))
                continue;

            var values = ParseCsvLine(lines[i]);
            var category = ReadRow(values, headers, columnMap);
            if (!string.IsNullOrWhiteSpace(category.Name))
                categories.Add(category);
        }

        return categories;
    }

    private static List<string> ReadHeaders(ExcelWorksheet worksheet)
    {
        int colCount = worksheet.Dimension?.Columns ?? 0;
        var headers = new List<string>();
        for (int col = 1; col <= colCount; col++)
        {
            var val = worksheet.Cells[1, col].Value?.ToString()?.Trim();
            headers.Add(string.IsNullOrEmpty(val) ? $"Col_{col}" : val);
        }
        return headers;
    }

    private static Dictionary<string, int> BuildColumnMap(List<string> headers)
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var normalizedHeaders = headers.Select(NormalizeHeader).ToList();

        foreach (var (standardField, aliases) in ColumnAliases)
        {
            for (int i = 0; i < normalizedHeaders.Count; i++)
            {
                var normHeader = normalizedHeaders[i];
                if (aliases.Any(alias => normHeader == alias))
                {
                    map[standardField] = i;
                    break;
                }

                if (aliases.Any(alias => normHeader.Contains(alias)))
                {
                    if (!map.ContainsKey(standardField))
                        map[standardField] = i;
                }
            }
        }

        return map;
    }

    private static L2Category ReadRow(int rowIdx, ExcelWorksheet worksheet, List<string> headers, Dictionary<string, int> columnMap)
    {
        string GetValue(string key)
        {
            if (!columnMap.TryGetValue(key, out var colIndex) || colIndex >= headers.Count)
                return string.Empty;
            return worksheet.Cells[rowIdx, colIndex + 1].Value?.ToString()?.Trim() ?? string.Empty;
        }

        return new L2Category
        {
            Name = GetValue("name"),
            Keywords = ParseKeywords(GetValue("keywords")),
            Description = GetValue("description")
        };
    }

    private static L2Category ReadRow(List<string> values, List<string> headers, Dictionary<string, int> columnMap)
    {
        string GetValue(string key)
        {
            if (!columnMap.TryGetValue(key, out var colIndex) || colIndex >= values.Count)
                return string.Empty;
            return values[colIndex].Trim();
        }

        return new L2Category
        {
            Name = GetValue("name"),
            Keywords = ParseKeywords(GetValue("keywords")),
            Description = GetValue("description")
        };
    }

    private static List<string> ParseKeywords(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return new List<string>();

        return text.Split(new[] { ',', '，', ';', '；', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(k => k.Trim())
            .Where(k => !string.IsNullOrEmpty(k))
            .ToList();
    }

    private static string NormalizeHeader(string text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;
        return text.Replace(" ", "").Replace("\t", "").ToLowerInvariant();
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
