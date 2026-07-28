using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TimeMatch.Wpf.Models;

namespace TimeMatch.Wpf.Services;

public class MatchStats
{
    public int TotalVideos { get; set; }
    public int TableMatched { get; set; }
    public int NewAdded { get; set; }
    public int VideoMissing { get; set; }
}

public static class Matcher
{
    public static (List<MatchResult> Results, MatchStats Stats) MatchVideosWithTable(
        string videoFolder,
        List<TableRow> tableRows,
        ColumnMapper mapper,
        IProgress<double>? progress = null)
    {
        var results = new List<MatchResult>();
        var stats = new MatchStats();

        if (!Directory.Exists(videoFolder))
            return (results, stats);

        var videos = VideoScanner.Scan(videoFolder);
        stats.TotalVideos = videos.Count;

        // 建立表格索引：标准化视频编号 -> TableRow
        var tableIndex = new Dictionary<string, TableRow>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in tableRows)
        {
            var key = NormalizeId(row.VideoId);
            if (!string.IsNullOrEmpty(key) && !tableIndex.ContainsKey(key))
                tableIndex[key] = row;
        }

        var matchedTableIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < videos.Count; i++)
        {
            var video = videos[i];
            var videoId = ExtractVideoId(video.FileName);
            var videoIdNorm = NormalizeId(videoId);
            var videoInfo = VideoInfoService.ReadInfo(video.FilePath);

            if (tableIndex.TryGetValue(videoIdNorm, out var tableRow))
            {
                matchedTableIds.Add(videoIdNorm);
                results.Add(BuildMatchedRow(tableRow, videoInfo, mapper, true));
            }
            else
            {
                results.Add(BuildNewVideoRow(videoInfo));
            }

            progress?.Report((i + 1.0) / videos.Count);
        }

        // 表格中有但视频缺失的行
        foreach (var (idNorm, tableRow) in tableIndex)
        {
            if (!matchedTableIds.Contains(idNorm))
            {
                results.Add(BuildMissingRow(tableRow, mapper));
            }
        }

        stats.TableMatched = matchedTableIds.Count;
        stats.NewAdded = results.Count(r => r.SourceTag == "新增(无分镜)");
        stats.VideoMissing = results.Count(r => r.SourceTag == "视频缺失");

        return (results, stats);
    }

    public static List<MatchResult> BuildFromTableOnly(
        List<TableRow> tableRows,
        ColumnMapper mapper,
        IProgress<double>? progress = null)
    {
        var results = new List<MatchResult>();

        for (int i = 0; i < tableRows.Count; i++)
        {
            var row = tableRows[i];
            var result = new MatchResult
            {
                FileName = row.VideoId,
                RelativePath = row.VideoId,
                RequirementText = row.RequirementText,
                TableDuration = row.Duration,
                ActualDuration = row.Duration,
                FormattedDuration = FormatDuration(row.Duration),
                SourceTag = "表中已有",
                ReadStatus = "视频未找到",
                Priority = row.Priority,
                Background = row.Background,
                Note = row.Note,
                Owner = row.Owner,
                Progress = row.Progress,
                DifficultyLevel = row.DifficultyLevel
            };

            // 尝试按路径读取视频
            if (!string.IsNullOrEmpty(row.VideoId))
            {
                var possiblePaths = new[] { row.VideoId, Path.Combine(Directory.GetCurrentDirectory(), row.VideoId) };
                foreach (var path in possiblePaths)
                {
                    if (File.Exists(path))
                    {
                        var info = VideoInfoService.ReadInfo(path);
                        result.ActualDuration = info.DurationSeconds;
                        result.FormattedDuration = FormatDuration(info.DurationSeconds);
                        result.ReadStatus = info.ReadStatus;
                        break;
                    }
                }
            }

            AddDurationMarkers(result);
            AddExtraColumns(result, row.RawData, mapper);
            results.Add(result);
            progress?.Report((i + 1.0) / tableRows.Count);
        }

        return results;
    }

    public static List<MatchResult> BuildFromVideosOnly(
        string videoFolder,
        IProgress<double>? progress = null)
    {
        var results = new List<MatchResult>();
        if (!Directory.Exists(videoFolder))
            return results;

        var videos = VideoScanner.Scan(videoFolder);
        for (int i = 0; i < videos.Count; i++)
        {
            var video = videos[i];
            var info = VideoInfoService.ReadInfo(video.FilePath);
            var result = new MatchResult
            {
                FileName = video.FileName,
                RelativePath = video.RelativePath,
                ActualDuration = info.DurationSeconds,
                FormattedDuration = FormatDuration(info.DurationSeconds),
                SourceTag = "新增(无分镜)",
                ReadStatus = info.ReadStatus
            };
            AddDurationMarkers(result);
            results.Add(result);
            progress?.Report((i + 1.0) / videos.Count);
        }

        return results;
    }

    private static MatchResult BuildMatchedRow(TableRow tableRow, VideoEntry videoInfo, ColumnMapper mapper, bool fromTable)
    {
        var result = new MatchResult
        {
            FileName = videoInfo.FileName,
            RelativePath = videoInfo.RelativePath,
            RequirementText = tableRow.RequirementText,
            ActualDuration = videoInfo.DurationSeconds,
            FormattedDuration = FormatDuration(videoInfo.DurationSeconds),
            TableDuration = tableRow.Duration,
            SourceTag = "表中已有",
            ReadStatus = videoInfo.ReadStatus,
            Priority = tableRow.Priority,
            Background = tableRow.Background,
            Note = tableRow.Note,
            Owner = tableRow.Owner,
            Progress = tableRow.Progress,
            DifficultyLevel = tableRow.DifficultyLevel
        };

        AddDurationMarkers(result);
        AddDurationCheck(result);
        AddExtraColumns(result, tableRow.RawData, mapper);
        return result;
    }

    private static MatchResult BuildNewVideoRow(VideoEntry videoInfo)
    {
        var result = new MatchResult
        {
            FileName = videoInfo.FileName,
            RelativePath = videoInfo.RelativePath,
            ActualDuration = videoInfo.DurationSeconds,
            FormattedDuration = FormatDuration(videoInfo.DurationSeconds),
            SourceTag = "新增(无分镜)",
            ReadStatus = videoInfo.ReadStatus
        };
        AddDurationMarkers(result);
        return result;
    }

    private static MatchResult BuildMissingRow(TableRow tableRow, ColumnMapper mapper)
    {
        var result = new MatchResult
        {
            FileName = string.Empty,
            RelativePath = tableRow.VideoId,
            RequirementText = tableRow.RequirementText,
            ActualDuration = tableRow.Duration,
            FormattedDuration = FormatDuration(tableRow.Duration),
            TableDuration = tableRow.Duration,
            SourceTag = "视频缺失",
            ReadStatus = "视频缺失",
            Priority = tableRow.Priority,
            Background = tableRow.Background,
            Note = tableRow.Note,
            Owner = tableRow.Owner,
            Progress = tableRow.Progress,
            DifficultyLevel = tableRow.DifficultyLevel
        };
        AddDurationMarkers(result);
        AddExtraColumns(result, tableRow.RawData, mapper);
        return result;
    }

    private static void AddDurationMarkers(MatchResult result)
    {
        if (result.ActualDuration.HasValue)
        {
            var rounded = DurationRounding.Round(result.ActualDuration.Value);
            result.ActualDuration = rounded;
            result.FormattedDuration = FormatDuration(rounded);
            result.Below2Seconds = rounded < 2.0;
            result.Below4Seconds = rounded < 4.0;
            result.CorrectedDuration = rounded <= 4.0 ? 4.0 : rounded;
        }
        else
        {
            result.Below2Seconds = false;
            result.Below4Seconds = false;
            result.CorrectedDuration = null;
        }
    }

    private static void AddDurationCheck(MatchResult result)
    {
        if (!result.ActualDuration.HasValue || !result.TableDuration.HasValue)
        {
            result.DurationCheck = string.Empty;
            return;
        }

        var actualRounded = Math.Round(result.ActualDuration.Value);
        var tableRounded = Math.Round(result.TableDuration.Value);

        if (actualRounded == tableRounded)
        {
            result.DurationCheck = "一致";
        }
        else
        {
            result.DurationCheck = $"不一致(表{tableRounded}s/实{actualRounded}s)";
        }
    }

    private static void AddExtraColumns(MatchResult result, Dictionary<string, object?> rawData, ColumnMapper mapper)
    {
        foreach (var col in mapper.ExtraColumns)
        {
            if (rawData.TryGetValue(col, out var value))
            {
                result.ExtraColumns[col] = value;
            }
        }
    }

    private static string FormatDuration(double? seconds)
    {
        if (!seconds.HasValue)
            return string.Empty;
        var ts = TimeSpan.FromSeconds(seconds.Value);
        return $"{ts.Hours:D2}:{ts.Minutes:D2}:{ts.Seconds:D2}";
    }

    private static string ExtractVideoId(string fileName)
    {
        return Path.GetFileNameWithoutExtension(fileName);
    }

    private static string NormalizeId(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return string.Empty;
        return id.Trim().ToLowerInvariant();
    }
}
