using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using TimeMatch.Wpf.Models;

namespace TimeMatch.Wpf.Services;

/// <summary>
/// 视频合并 / 拆分服务。
/// 把多个低分辨率视频统一高清化并合并成一个视频，同时生成 CSV 记录表；
/// 后续可读取 CSV 把合并视频按原时长切回原来的文件名。
/// </summary>
public class VideoMergeSplitService
{
    private static readonly HashSet<string> SupportedExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mov", ".avi", ".mkv", ".flv", ".wmv", ".webm", ".m4v", ".ts", ".mts", ".m2ts"
    };

    private readonly string _ffmpegPath;
    private readonly string _ffprobePath;

    public VideoMergeSplitService()
    {
        _ffmpegPath = ResolveToolPath("ffmpeg");
        _ffprobePath = ResolveToolPath("ffprobe");
    }

    private static string ResolveToolPath(string name)
    {
        var candidates = new List<string>
        {
            Path.Combine(AppContext.BaseDirectory, "tools", $"{name}.exe"),
        };

        try
        {
            var mainModule = Process.GetCurrentProcess().MainModule?.FileName;
            if (!string.IsNullOrEmpty(mainModule))
            {
                var mainDir = Path.GetDirectoryName(mainModule);
                if (!string.IsNullOrEmpty(mainDir))
                    candidates.Add(Path.Combine(mainDir, "tools", $"{name}.exe"));
            }
        }
        catch { }

        foreach (var path in candidates)
        {
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
                return path;
        }

        return name;
    }

    public bool IsAvailable => File.Exists(_ffmpegPath) && File.Exists(_ffprobePath);

    #region Merge

    public async Task<(bool success, string error)> MergeAsync(
        string inputDir,
        string outputVideoPath,
        string? tablePath,
        int width,
        int height,
        double fps,
        int crf,
        string preset,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        try
        {
            if (!Directory.Exists(inputDir))
                return (false, $"输入目录不存在：{inputDir}");

            var videos = Directory.EnumerateFiles(inputDir, "*.*", SearchOption.TopDirectoryOnly)
                .Where(f => SupportedExts.Contains(Path.GetExtension(f)))
                .OrderBy(f => f, NaturalStringComparer.Instance)
                .ToList();

            if (videos.Count == 0)
                return (false, $"目录中没有找到受支持的视频文件：{inputDir}");

            var tmpDir = Path.Combine(Path.GetTempPath(), $"video_merge_{Guid.NewGuid()}");
            Directory.CreateDirectory(tmpDir);

            var clipInfos = new List<ClipInfo>();
            for (int i = 0; i < videos.Count; i++)
            {
                var info = await GetVideoInfoAsync(videos[i]);
                var roundedDuration = RoundDuration(info.Duration, fps);
                clipInfos.Add(new ClipInfo
                {
                    SourcePath = videos[i],
                    OriginalDuration = info.Duration,
                    RoundedDuration = roundedDuration,
                    Width = info.Width,
                    Height = info.Height,
                    Fps = info.Fps,
                    HasAudio = info.HasAudio
                });
            }

            var normalizedFiles = new List<string>();
            double totalProgressWeight = clipInfos.Count + 1.0; // normalize + concat
            double completedWeight = 0;

            for (int i = 0; i < clipInfos.Count; i++)
            {
                var info = clipInfos[i];
                var normFile = Path.Combine(tmpDir, $"{i:D5}_{Path.GetFileNameWithoutExtension(info.SourcePath)}.mov");
                var normalizeProgress = new Progress<double>(p =>
                {
                    var total = (completedWeight + p) / totalProgressWeight;
                    progress?.Report(total);
                });

                var (ok, err) = await NormalizeVideoAsync(
                    info.SourcePath, normFile, width, height, fps, crf, preset,
                    info.HasAudio, info.RoundedDuration, normalizeProgress, ct);

                if (!ok)
                {
                    TryDeleteDirectory(tmpDir);
                    return (false, $"标准化失败 [{info.SourcePath}]：{err}");
                }

                normalizedFiles.Add(normFile);
                completedWeight += 1.0;
            }

            // concat list
            var concatListPath = Path.Combine(tmpDir, "concat_list.txt");
            await File.WriteAllLinesAsync(concatListPath,
                normalizedFiles.Select(f => $"file '{f.Replace("'", "'\\''")}'"), ct);

            Directory.CreateDirectory(Path.GetDirectoryName(outputVideoPath)!);

            var concatProgress = new Progress<double>(p =>
            {
                var total = (completedWeight + p) / totalProgressWeight;
                progress?.Report(total);
            });

            var concatArgs = $"-y -hide_banner -f concat -safe 0 -i \"{concatListPath}\" -c:v copy -c:a aac -b:a 192k -ar 48000 -ac 2 -movflags +faststart \"{outputVideoPath}\"";
            var (concatOk, concatErr) = await RunFfmpegWithProgressAsync(concatArgs, concatProgress, ct);
            if (!concatOk)
            {
                TryDeleteDirectory(tmpDir);
                return (false, $"拼接失败：{concatErr}");
            }

            completedWeight += 1.0;
            progress?.Report(1.0);

            // generate table
            var finalTablePath = string.IsNullOrEmpty(tablePath) ? Path.ChangeExtension(outputVideoPath, ".csv") : tablePath;
            Directory.CreateDirectory(Path.GetDirectoryName(finalTablePath)!);
            WriteClipTable(finalTablePath, clipInfos, width, height, fps);

            TryDeleteDirectory(tmpDir);
            return (true, string.Empty);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private async Task<(bool success, string error)> NormalizeVideoAsync(
        string srcPath,
        string dstPath,
        int width,
        int height,
        double fps,
        int crf,
        string preset,
        bool hasAudio,
        double duration,
        IProgress<double>? progress,
        CancellationToken ct)
    {
        var frameCount = Math.Max(1, (int)Math.Round(duration * fps));

        var vf = $"scale={width}:{height}:force_original_aspect_ratio=decrease:flags=lanczos," +
                 $"pad={width}:{height}:(ow-iw)/2:(oh-ih)/2:black," +
                 $"setsar=1,fps={fps.ToString(CultureInfo.InvariantCulture)}," +
                 $"trim=end_frame={frameCount},tpad=stop_mode=clone:stop_duration={duration.ToString(CultureInfo.InvariantCulture)}";

        var af = $"aresample=48000,aformat=sample_fmts=s16:channel_layouts=stereo," +
                 $"apad=pad_dur={duration.ToString(CultureInfo.InvariantCulture)},atrim=end={duration.ToString(CultureInfo.InvariantCulture)}";

        var argsBuilder = new StringBuilder();
        argsBuilder.Append($"-y -hide_banner -i \"{srcPath}\" ");

        if (!hasAudio)
        {
            argsBuilder.Append("-f lavfi -i anullsrc=r=48000:cl=stereo ");
            argsBuilder.Append("-map 0:v:0 -map 1:a:0 ");
        }

        argsBuilder.Append($"-t {duration.ToString(CultureInfo.InvariantCulture)} ");
        argsBuilder.Append($"-vf \"{vf}\" -af \"{af}\" ");
        argsBuilder.Append($"-c:v libx264 -preset {preset} -crf {crf} -pix_fmt yuv420p ");
        argsBuilder.Append("-c:a pcm_s16le -ar 48000 -ac 2 ");
        argsBuilder.Append($"\"{dstPath}\"");

        return await RunFfmpegWithProgressAsync(argsBuilder.ToString(), progress, ct);
    }

    #endregion

    #region Split

    public async Task<(bool success, string error, int splitCount)> SplitAsync(
        string mergedVideoPath,
        string tablePath,
        string outputDir,
        bool useCopyCodec,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        try
        {
            if (!File.Exists(mergedVideoPath))
                return (false, $"合并视频不存在：{mergedVideoPath}", 0);
            if (!File.Exists(tablePath))
                return (false, $"记录表不存在：{tablePath}", 0);

            Directory.CreateDirectory(outputDir);

            var rows = ReadClipTable(tablePath);
            if (rows.Count == 0)
                return (false, "记录表为空", 0);

            var mergedFps = await GetVideoFpsAsync(mergedVideoPath);
            var audioSampleRate = await GetAudioSampleRateAsync(mergedVideoPath);

            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                if (row.Duration <= 0)
                    continue;

                var targetFps = row.TargetFps > 0 ? row.TargetFps : (mergedFps > 0 ? mergedFps : 60.0);
                var outName = Path.GetFileNameWithoutExtension(row.OriginalFilename);
                var ext = Path.GetExtension(row.OriginalFilename);
                if (string.IsNullOrEmpty(ext) || !SupportedExts.Contains(ext))
                    ext = ".mp4";

                var outPath = Path.Combine(outputDir, outName + ext);
                var suffix = 1;
                while (File.Exists(outPath))
                {
                    outPath = Path.Combine(outputDir, $"{outName}_{suffix:D4}{ext}");
                    suffix++;
                }

                var argsBuilder = new StringBuilder();
                argsBuilder.Append($"-y -hide_banner -i \"{mergedVideoPath}\" ");

                if (useCopyCodec)
                {
                    argsBuilder.Append($"-ss {row.StartTime.ToString(CultureInfo.InvariantCulture)} " +
                                       $"-t {row.Duration.ToString(CultureInfo.InvariantCulture)} " +
                                       "-c copy -map 0 ");
                }
                else
                {
                    var startFrame = (int)Math.Round(row.StartTime * targetFps);
                    var endFrame = (int)Math.Round((row.StartTime + row.Duration) * targetFps);
                    var vf = $"trim=start_frame={startFrame}:end_frame={endFrame},setpts=PTS-STARTPTS";
                    var af = $"atrim=start={row.StartTime.ToString(CultureInfo.InvariantCulture)}:" +
                             $"end={row.EndTime.ToString(CultureInfo.InvariantCulture)},asetpts=PTS-STARTPTS";

                    argsBuilder.Append($"-vf \"{vf}\" -af \"{af}\" ");
                    argsBuilder.Append("-c:v libx264 -preset fast -crf 18 ");
                    argsBuilder.Append($"-r {targetFps.ToString(CultureInfo.InvariantCulture)} ");
                    argsBuilder.Append("-c:a aac -b:a 192k ");
                    argsBuilder.Append($"-ar {audioSampleRate} -ac 2 ");
                }

                argsBuilder.Append($"\"{outPath}\"");

                var (ok, err) = await RunFfmpegWithProgressAsync(argsBuilder.ToString(), null, ct);
                if (!ok)
                    return (false, $"拆分失败 [{row.OriginalFilename}]：{err}", i);

                progress?.Report((i + 1.0) / rows.Count);
            }

            progress?.Report(1.0);
            return (true, string.Empty, rows.Count);
        }
        catch (Exception ex)
        {
            return (false, ex.Message, 0);
        }
    }

    #endregion

    #region Helpers

    private static double RoundDuration(double duration, double fps)
    {
        if (duration <= 0)
            return 1.0;

        var integer = (int)Math.Floor(duration);
        var frac = duration - integer;
        var rounded = frac > 0.7 ? integer + 1.0 : (double)integer;
        return rounded < 1.0 ? 1.0 : rounded;
    }

    private record VideoInfo(double Duration, int Width, int Height, double Fps, bool HasAudio);

    private class ClipInfo
    {
        public string SourcePath { get; set; } = string.Empty;
        public double OriginalDuration { get; set; }
        public double RoundedDuration { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public double Fps { get; set; }
        public bool HasAudio { get; set; }
    }

    private async Task<VideoInfo> GetVideoInfoAsync(string path)
    {
        var args = $"-v error -select_streams v:0 -show_entries stream=width,height,r_frame_rate,duration " +
                   $"-show_entries format=duration -of json \"{path}\"";
        var output = await RunFfprobeAsync(args);
        using var doc = JsonDocument.Parse(output);
        var root = doc.RootElement;

        var stream = root.GetProperty("streams")[0];
        var fmt = root.GetProperty("format");

        var width = stream.TryGetProperty("width", out var w) ? w.GetInt32() : 0;
        var height = stream.TryGetProperty("height", out var h) ? h.GetInt32() : 0;

        var fps = 0.0;
        if (stream.TryGetProperty("r_frame_rate", out var rf) && rf.GetString() is string rate && rate.Contains('/'))
        {
            var parts = rate.Split('/');
            if (parts.Length == 2 &&
                double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var num) &&
                double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var den) &&
                den != 0)
            {
                fps = num / den;
            }
        }

        var duration = 0.0;
        if (stream.TryGetProperty("duration", out var sd) && sd.TryGetDouble(out var sdv) && sdv > 0)
            duration = sdv;
        else if (fmt.TryGetProperty("duration", out var fd) && fd.TryGetDouble(out var fdv) && fdv > 0)
            duration = fdv;

        var hasAudio = await HasAudioStreamAsync(path);

        return new VideoInfo(duration, width, height, fps, hasAudio);
    }

    private async Task<bool> HasAudioStreamAsync(string path)
    {
        var args = $"-v error -select_streams a:0 -show_entries stream=codec_type -of json \"{path}\"";
        var output = await RunFfprobeAsync(args);
        try
        {
            using var doc = JsonDocument.Parse(output);
            return doc.RootElement.GetProperty("streams").GetArrayLength() > 0;
        }
        catch
        {
            return false;
        }
    }

    private async Task<double> GetVideoFpsAsync(string path)
    {
        var args = $"-v error -select_streams v:0 -show_entries stream=r_frame_rate -of default=noprint_wrappers=1:nokey=1 \"{path}\"";
        var output = await RunFfprobeAsync(args);
        if (string.IsNullOrWhiteSpace(output)) return 0;
        var parts = output.Trim().Split('/');
        if (parts.Length == 2 &&
            double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var num) &&
            double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var den) &&
            den != 0)
        {
            return num / den;
        }
        return 0;
    }

    private async Task<int> GetAudioSampleRateAsync(string path)
    {
        var args = $"-v error -select_streams a:0 -show_entries stream=sample_rate -of default=noprint_wrappers=1:nokey=1 \"{path}\"";
        var output = await RunFfprobeAsync(args);
        if (int.TryParse(output.Trim(), out var rate))
            return rate;
        return 48000;
    }

    private static void WriteClipTable(string path, List<ClipInfo> clips, int width, int height, double fps)
    {
        var sb = new StringBuilder();
        sb.AppendLine("index,original_filename,start_time,end_time,duration,original_duration,original_resolution,original_fps,target_resolution,target_fps");

        var start = 0.0;
        for (int i = 0; i < clips.Count; i++)
        {
            var c = clips[i];
            var end = start + c.RoundedDuration;
            sb.AppendLine($"{i + 1},{c.SourcePath},{start:F6},{end:F6},{c.RoundedDuration:F6},{c.OriginalDuration:F6},{c.Width}x{c.Height},{c.Fps:F3},{width}x{height},{fps:F3}");
            start = end;
        }

        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
    }

    private static List<ClipRecord> ReadClipTable(string path)
    {
        var lines = File.ReadAllLines(path, Encoding.UTF8);
        if (lines.Length < 2) return new List<ClipRecord>();

        var headers = lines[0].TrimStart('\uFEFF').Split(',');
        var records = new List<ClipRecord>();

        for (int i = 1; i < lines.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i])) continue;
            var values = lines[i].Split(',');
            if (values.Length < 6) continue;

            var record = new ClipRecord();
            for (int j = 0; j < Math.Min(headers.Length, values.Length); j++)
            {
                var header = headers[j].Trim().ToLowerInvariant();
                var value = values[j].Trim();
                switch (header)
                {
                    case "index": int.TryParse(value, out var idx); record.Index = idx; break;
                    case "original_filename": record.OriginalFilename = value; break;
                    case "start_time": double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var st); record.StartTime = st; break;
                    case "end_time": double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var et); record.EndTime = et; break;
                    case "original_duration": double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var od); record.OriginalDuration = od; break;
                    case "original_resolution": record.OriginalResolution = value; break;
                    case "original_fps": double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var of); record.OriginalFps = of; break;
                    case "target_resolution": record.TargetResolution = value; break;
                    case "target_fps": double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var tf); record.TargetFps = tf; break;
                }
            }
            records.Add(record);
        }

        return records;
    }

    private static void TryDeleteDirectory(string path)
    {
        try { Directory.Delete(path, true); } catch { }
    }

    private async Task<string> RunFfprobeAsync(string arguments)
    {
        if (!File.Exists(_ffprobePath))
            return string.Empty;

        var psi = new ProcessStartInfo(_ffprobePath, arguments)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            CreateNoWindow = true
        };

        using var process = new Process { StartInfo = psi };
        process.Start();
        var output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        return output;
    }

    private async Task<(bool success, string error)> RunFfmpegWithProgressAsync(
        string arguments,
        IProgress<double>? progress,
        CancellationToken ct)
    {
        var psi = new ProcessStartInfo(_ffmpegPath, "-nostdin " + arguments)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        using var process = new Process { StartInfo = psi };
        var tcs = new TaskCompletionSource<bool>();
        var errorBuilder = new StringBuilder();
        var durationRegex = new Regex(@"Duration: (\d{2}):(\d{2}):(\d{2}\.\d{2})");
        var timeRegex = new Regex(@"time=(\d{2}):(\d{2}):(\d{2}\.\d{2})");
        double totalSeconds = 0;

        process.ErrorDataReceived += (s, e) =>
        {
            if (string.IsNullOrEmpty(e.Data)) return;
            errorBuilder.AppendLine(e.Data);

            if (totalSeconds == 0)
            {
                var durMatch = durationRegex.Match(e.Data);
                if (durMatch.Success)
                {
                    totalSeconds = int.Parse(durMatch.Groups[1].Value) * 3600
                                 + int.Parse(durMatch.Groups[2].Value) * 60
                                 + double.Parse(durMatch.Groups[3].Value, CultureInfo.InvariantCulture);
                }
            }
            else
            {
                var timeMatch = timeRegex.Match(e.Data);
                if (timeMatch.Success && progress != null)
                {
                    var current = int.Parse(timeMatch.Groups[1].Value) * 3600
                                + int.Parse(timeMatch.Groups[2].Value) * 60
                                + double.Parse(timeMatch.Groups[3].Value, CultureInfo.InvariantCulture);
                    progress.Report(Math.Min(current / totalSeconds, 1.0));
                }
            }
        };

        process.Start();
        process.BeginErrorReadLine();

        using (ct.Register(() => { try { process.Kill(); } catch { } }))
        {
            await process.WaitForExitAsync(ct);
        }

        progress?.Report(1.0);
        var error = process.ExitCode == 0
            ? string.Empty
            : $"命令: ffmpeg {arguments}\n{GetLastErrorLines(errorBuilder.ToString(), 100)}";
        return (process.ExitCode == 0, error);
    }

    private static string GetLastErrorLines(string stderr, int maxLines)
    {
        if (string.IsNullOrWhiteSpace(stderr)) return "未知错误";
        var lines = stderr.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                          .Where(l => !string.IsNullOrWhiteSpace(l))
                          .ToList();
        var skipped = lines.Count > maxLines ? lines.Count - maxLines : 0;
        var lastLines = lines.Skip(skipped).ToList();
        return skipped > 0
            ? $"...(省略 {skipped} 行)\n{string.Join("\n", lastLines)}"
            : string.Join("\n", lastLines);
    }

    private class NaturalStringComparer : IComparer<string>
    {
        public static NaturalStringComparer Instance { get; } = new();

        public int Compare(string? x, string? y)
        {
            return string.Compare(Normalize(x), Normalize(y), StringComparison.OrdinalIgnoreCase);
        }

        private static string Normalize(string? s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            var parts = Regex.Split(Path.GetFileName(s), @"(\d+)");
            return string.Join("\0", parts.Select(p => int.TryParse(p, out var n) ? n.ToString("D10") : p));
        }
    }

    #endregion
}
