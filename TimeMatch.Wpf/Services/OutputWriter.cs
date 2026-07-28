using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OfficeOpenXml;
using OfficeOpenXml.Style;
using TimeMatch.Wpf.Models;

namespace TimeMatch.Wpf.Services;

public static class OutputWriter
{
    private static readonly Dictionary<string, string> DisplayNameMap = new()
    {
        ["FileName"] = "文件名",
        ["Priority"] = "优先级",
        ["RequirementText"] = "修改要求",
        ["Category"] = "需求分类",
        ["EffectPrompt"] = "特效提示词参考",
        ["ClassificationReason"] = "特效描述",
        ["DifficultyLevel"] = "难度等级",
        ["ActualDuration"] = "原始时长",
        ["CorrectedDuration"] = "修正时长",
        ["RelativePath"] = "相对路径",
        ["Background"] = "背景处理",
        ["Note"] = "备注",
        ["Owner"] = "负责人",
        ["Progress"] = "当前进度",
        ["Below4Seconds"] = "低于4秒标记",
        ["Below2Seconds"] = "低于2秒标记",
        ["DurationCheck"] = "时长校验",
        ["SourceTag"] = "来源标记"
    };

    private static readonly List<string> PriorityColumns = new()
    {
        "文件名", "优先级", "修改要求", "需求分类", "难度等级", "特效提示词参考", "特效描述", "原始时长", "修正时长",
        "相对路径", "背景处理", "备注", "负责人", "当前进度",
        "低于4秒标记", "低于2秒标记", "时长校验", "来源标记"
    };

    public static void WriteExcel(
        List<MatchResult> rows,
        string outputPath,
        List<string> extraColumns,
        IProgress<double>? progress = null)
    {
        if (rows.Count == 0)
            return;

        ExcelPackage.LicenseContext = LicenseContext.NonCommercial;

        using var package = new ExcelPackage();
        var worksheet = package.Workbook.Worksheets.Add("整合结果");

        // 构建列顺序
        var columnOrder = BuildColumnOrder(rows, extraColumns);

        // 写入表头
        for (int col = 0; col < columnOrder.Count; col++)
        {
            var cell = worksheet.Cells[1, col + 1];
            cell.Value = DisplayNameMap.GetValueOrDefault(columnOrder[col], columnOrder[col]);
            cell.Style.Font.Bold = true;
        }

        // 自动筛选
        var lastDataRow = rows.Count + 1;
        var lastDataCol = columnOrder.Count;
        worksheet.Cells[1, 1, lastDataRow, lastDataCol].AutoFilter = true;

        // 定位特殊列
        var durationCol = columnOrder.IndexOf("ActualDuration") + 1;
        var checkCol = columnOrder.IndexOf("DurationCheck") + 1;

        // 颜色填充
        var redFill = worksheet.Cells[1, 1].Style.Fill;
        redFill.PatternType = ExcelFillStyle.Solid;
        redFill.BackgroundColor.SetColor(System.Drawing.Color.FromArgb(255, 153, 153));

        var lightBlueFill = worksheet.Cells[1, 1].Style.Fill;
        lightBlueFill.PatternType = ExcelFillStyle.Solid;
        lightBlueFill.BackgroundColor.SetColor(System.Drawing.Color.FromArgb(153, 204, 255));

        var yellowFill = worksheet.Cells[1, 1].Style.Fill;
        yellowFill.PatternType = ExcelFillStyle.Solid;
        yellowFill.BackgroundColor.SetColor(System.Drawing.Color.FromArgb(255, 255, 153));

        // 写入数据
        for (int rowIdx = 0; rowIdx < rows.Count; rowIdx++)
        {
            var row = rows[rowIdx];
            for (int colIdx = 0; colIdx < columnOrder.Count; colIdx++)
            {
                var value = GetPropertyValue(row, columnOrder[colIdx]);
                worksheet.Cells[rowIdx + 2, colIdx + 1].Value = value;
            }

            // 低于2秒：原始时长红色
            if (row.Below2Seconds && durationCol > 0)
            {
                worksheet.Cells[rowIdx + 2, durationCol].Style.Fill.PatternType = ExcelFillStyle.Solid;
                worksheet.Cells[rowIdx + 2, durationCol].Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.FromArgb(255, 153, 153));
            }
            // 低于4秒但不低于2秒：原始时长浅蓝
            else if (row.Below4Seconds && durationCol > 0)
            {
                worksheet.Cells[rowIdx + 2, durationCol].Style.Fill.PatternType = ExcelFillStyle.Solid;
                worksheet.Cells[rowIdx + 2, durationCol].Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.FromArgb(153, 204, 255));
            }

            // 时长校验不一致：黄色
            if (!string.IsNullOrEmpty(row.DurationCheck) && row.DurationCheck.Contains("不一致") && checkCol > 0)
            {
                worksheet.Cells[rowIdx + 2, checkCol].Style.Fill.PatternType = ExcelFillStyle.Solid;
                worksheet.Cells[rowIdx + 2, checkCol].Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.FromArgb(255, 255, 153));
            }

            progress?.Report((rowIdx + 1.0) / rows.Count);
        }

        // 统计
        var statRow = rows.Count + 3;
        worksheet.Cells[statRow, 1].Value = "=== 统计 ===";
        worksheet.Cells[statRow, 1].Style.Font.Bold = true;

        var totalDuration = rows.Sum(r => r.ActualDuration ?? 0);
        var correctedDuration = rows.Sum(r => r.CorrectedDuration ?? 0);
        var below4Count = rows.Count(r => r.Below4Seconds);
        var below2Count = rows.Count(r => r.Below2Seconds);
        var below2TotalDuration = rows.Where(r => r.Below2Seconds).Sum(r => r.ActualDuration ?? 0);

        worksheet.Cells[statRow + 1, 1].Value = "总视频数:";
        worksheet.Cells[statRow + 1, 2].Value = rows.Count;

        worksheet.Cells[statRow + 2, 1].Value = "所有视频总时长(秒):";
        worksheet.Cells[statRow + 2, 2].Value = Math.Round(totalDuration, 2);

        worksheet.Cells[statRow + 3, 1].Value = "修正总时长(秒):";
        worksheet.Cells[statRow + 3, 2].Value = Math.Round(correctedDuration, 2);

        worksheet.Cells[statRow + 4, 1].Value = "低于4秒视频数量:";
        worksheet.Cells[statRow + 4, 2].Value = below4Count;

        worksheet.Cells[statRow + 5, 1].Value = "低于2秒视频数量:";
        worksheet.Cells[statRow + 5, 2].Value = below2Count;

        worksheet.Cells[statRow + 6, 1].Value = "低于2秒视频总时长(秒):";
        worksheet.Cells[statRow + 6, 2].Value = Math.Round(below2TotalDuration, 2);

        // 难度统计
        var difficultyStatRow = statRow + 8;
        worksheet.Cells[difficultyStatRow, 1].Value = "=== 难度统计 ===";
        worksheet.Cells[difficultyStatRow, 1].Style.Font.Bold = true;

        var difficultyOffset = 1;
        foreach (var level in new[] { "L1", "L2", "L3", "L4", "L5" })
        {
            var levelRows = rows.Where(r => r.DifficultyLevel == level).ToList();
            var levelActualDuration = levelRows.Sum(r => r.ActualDuration ?? 0);
            var levelCorrectedDuration = levelRows.Sum(r => r.CorrectedDuration ?? 0);

            worksheet.Cells[difficultyStatRow + difficultyOffset, 1].Value = $"{level} 数量:";
            worksheet.Cells[difficultyStatRow + difficultyOffset, 2].Value = levelRows.Count;
            worksheet.Cells[difficultyStatRow + difficultyOffset + 1, 1].Value = $"{level} 实际总时长(秒):";
            worksheet.Cells[difficultyStatRow + difficultyOffset + 1, 2].Value = Math.Round(levelActualDuration, 2);
            worksheet.Cells[difficultyStatRow + difficultyOffset + 2, 1].Value = $"{level} 修正总时长(秒):";
            worksheet.Cells[difficultyStatRow + difficultyOffset + 2, 2].Value = Math.Round(levelCorrectedDuration, 2);

            difficultyOffset += 3;
        }

        // 列宽
        worksheet.Column(1).Width = 35;
        for (int col = 2; col <= columnOrder.Count; col++)
        {
            worksheet.Column(col).Width = 18;
        }

        // 特效提示词参考列加宽
        var effectPromptCol = columnOrder.IndexOf("EffectPrompt") + 1;
        if (effectPromptCol > 0)
        {
            worksheet.Column(effectPromptCol).Width = 45;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        package.SaveAs(new FileInfo(outputPath));
    }

    private static List<string> BuildColumnOrder(List<MatchResult> rows, List<string> extraColumns)
    {
        var allKeys = new HashSet<string>(PriorityColumns.Select(MapToPropertyName).Where(k => k != null)!);

        // 添加额外列
        foreach (var col in extraColumns)
        {
            allKeys.Add(col);
        }

        var result = new List<string>();
        foreach (var displayName in PriorityColumns)
        {
            var propName = MapToPropertyName(displayName);
            if (propName != null && allKeys.Contains(propName))
            {
                result.Add(propName);
            }
        }

        // 追加额外列
        foreach (var col in extraColumns)
        {
            if (!result.Contains(col))
            {
                result.Add(col);
            }
        }

        return result;
    }

    private static string? MapToPropertyName(string displayName)
    {
        return DisplayNameMap.FirstOrDefault(x => x.Value == displayName).Key;
    }

    private static object? GetPropertyValue(MatchResult row, string propertyName)
    {
        return propertyName switch
        {
            "FileName" => row.FileName,
            "Priority" => row.Priority,
            "RequirementText" => row.RequirementText,
            "Category" => row.Category,
            "EffectPrompt" => row.EffectPrompt,
            "ClassificationReason" => row.ClassificationReason,
            "DifficultyLevel" => row.DifficultyLevel,
            "ActualDuration" => row.ActualDuration,
            "CorrectedDuration" => row.CorrectedDuration,
            "RelativePath" => row.RelativePath,
            "Background" => row.Background,
            "Note" => row.Note,
            "Owner" => row.Owner,
            "Progress" => row.Progress,
            "Below4Seconds" => row.Below4Seconds ? "是" : "否",
            "Below2Seconds" => row.Below2Seconds ? "是" : "否",
            "DurationCheck" => row.DurationCheck,
            "SourceTag" => row.SourceTag,
            _ => row.ExtraColumns.TryGetValue(propertyName, out var value) ? value : null
        };
    }
}
