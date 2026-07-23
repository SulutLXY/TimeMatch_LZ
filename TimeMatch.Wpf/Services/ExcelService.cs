using System.IO;
using OfficeOpenXml;
using TimeMatch.Wpf.Models;

namespace TimeMatch.Wpf.Services;

public class ExcelService
{
    private static readonly string[] FileNameHeaders = new[]
    {
        "文件名", "文件名称", "素材名称", "视频名称", "文件", "name", "filename", "file name", "素材名", "视频名"
    };

    private static readonly string[] DurationHeaders = new[]
    {
        "原始时长", "时长", "目标时长", "视频时长", "时长(秒)", "时间", "duration", "time", "长度", "视频长度"
    };

    public ExcelService()
    {
        ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
    }

    public List<ExcelVideoEntry> ReadVideoEntries(string filePath)
    {
        var entries = new List<ExcelVideoEntry>();
        if (!File.Exists(filePath)) return entries;

        using var package = new ExcelPackage(new FileInfo(filePath));
        if (package.Workbook.Worksheets.Count == 0) return entries;

        foreach (var worksheet in package.Workbook.Worksheets)
        {
            var (fileNameColumn, durationColumn, headerRow) = FindHeaderColumns(worksheet);
            if (!fileNameColumn.HasValue || !durationColumn.HasValue || !headerRow.HasValue)
                continue;

            var rowCount = worksheet.Dimension?.Rows ?? 0;
            for (var row = headerRow.Value + 1; row <= rowCount; row++)
            {
                var fileName = worksheet.Cells[row, fileNameColumn.Value].Text?.Trim();
                var durationText = worksheet.Cells[row, durationColumn.Value].Text?.Trim();

                if (string.IsNullOrWhiteSpace(fileName)) continue;
                if (!TryParseDuration(durationText, out var duration)) continue;

                entries.Add(new ExcelVideoEntry
                {
                    FileName = fileName,
                    TargetDuration = duration
                });
            }

            if (entries.Count > 0)
                break;
        }

        return entries;
    }

    private static (int? fileNameColumn, int? durationColumn, int? headerRow) FindHeaderColumns(ExcelWorksheet worksheet)
    {
        var rowCount = worksheet.Dimension?.Rows ?? 0;
        var colCount = worksheet.Dimension?.Columns ?? 0;
        if (rowCount == 0 || colCount == 0) return (null, null, null);

        var maxHeaderRow = Math.Min(10, rowCount);
        for (var row = 1; row <= maxHeaderRow; row++)
        {
            int? fileNameColumn = null;
            int? durationColumn = null;
            int? fileNameScore = null;
            int? durationScore = null;

            for (var col = 1; col <= colCount; col++)
            {
                var header = worksheet.Cells[row, col].Text?.Trim();
                if (string.IsNullOrWhiteSpace(header)) continue;

                var normalized = header.Replace(" ", "").Replace("_", "").Replace("（", "(").Replace("）", ")").ToLowerInvariant();

                for (var i = 0; i < FileNameHeaders.Length; i++)
                {
                    var candidate = FileNameHeaders[i].Replace(" ", "").ToLowerInvariant();
                    if (normalized.Contains(candidate) || candidate.Contains(normalized))
                    {
                        if (fileNameScore == null || i < fileNameScore)
                        {
                            fileNameColumn = col;
                            fileNameScore = i;
                        }
                    }
                }

                for (var i = 0; i < DurationHeaders.Length; i++)
                {
                    var candidate = DurationHeaders[i].Replace(" ", "").ToLowerInvariant();
                    if (normalized.Contains(candidate) || candidate.Contains(normalized))
                    {
                        if (durationScore == null || i < durationScore)
                        {
                            durationColumn = col;
                            durationScore = i;
                        }
                    }
                }
            }

            if (fileNameColumn.HasValue && durationColumn.HasValue)
                return (fileNameColumn, durationColumn, row);
        }

        return (null, null, null);
    }

    private static bool TryParseDuration(string? text, out double duration)
    {
        duration = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;

        if (double.TryParse(text, out duration))
            return duration > 0;

        if (TimeSpan.TryParse(text, out var ts))
        {
            duration = ts.TotalSeconds;
            return duration > 0;
        }

        var cleaned = text.Trim().TrimEnd('s', 'S', '秒', ' ');
        if (double.TryParse(cleaned, out duration))
            return duration > 0;

        return false;
    }
}
