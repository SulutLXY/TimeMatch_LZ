using System;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using TimeMatch.Wpf.Models;

namespace TimeMatch.Wpf.Services;

public class FfmpegService
{
    private readonly string _ffmpegPath;

    public FfmpegService()
    {
        _ffmpegPath = ResolveFfmpegPath();
    }

    private static string ResolveFfmpegPath()
    {
        var candidatePaths = new List<string>
        {
            Path.Combine(AppContext.BaseDirectory, "tools", "ffmpeg.exe"),
        };

        try
        {
            var mainModule = Process.GetCurrentProcess().MainModule?.FileName;
            if (!string.IsNullOrEmpty(mainModule))
            {
                var mainDir = Path.GetDirectoryName(mainModule);
                if (!string.IsNullOrEmpty(mainDir))
                    candidatePaths.Add(Path.Combine(mainDir, "tools", "ffmpeg.exe"));
            }
        }
        catch { }

        foreach (var path in candidatePaths)
        {
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
                return path;
        }

        return "ffmpeg";
    }

    public bool IsAvailable => File.Exists(_ffmpegPath) || CanFindInPath();

    private bool CanFindInPath()
    {
        try
        {
            var psi = new ProcessStartInfo("ffmpeg", "-version")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            proc?.WaitForExit(3000);
            return proc?.ExitCode == 0;
        }
        catch { return false; }
    }

    public async Task<string?> GetVideoBitrateAsync(string videoPath)
    {
        var ffprobePath = _ffmpegPath.Replace("ffmpeg", "ffprobe");
        if (File.Exists(ffprobePath))
        {
            var args = $"-v error -select_streams v:0 -show_entries stream=bit_rate -of default=noprint_wrappers=1:nokey=1 \"{videoPath}\"";
            var output = await RunFfprobeAsync(args);
            if (!string.IsNullOrWhiteSpace(output)) return output.Trim();
        }

        return await GetBitrateFromFfmpegAsync(videoPath);
    }

    public async Task<(int width, int height, double duration)> GetVideoInfoAsync(string videoPath)
    {
        return await VideoInfoService.GetDimensionsAndDurationAsync(videoPath);
    }

    private async Task<string?> GetBitrateFromFfmpegAsync(string videoPath)
    {
        var psi = new ProcessStartInfo(_ffmpegPath, $"-nostdin -i \"{videoPath}\"")
        {
            UseShellExecute = false,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        using var process = new Process { StartInfo = psi };
        var streamBitrateRegex = new Regex(@"Video:.*?\,\s*(\d+)\s*kb/s");
        var durationBitrateRegex = new Regex(@"Duration:\s*\d{2}:\d{2}:\d{2}\.\d{2}.*bitrate:\s*(\d+)\s*kb/s");
        var tcs = new TaskCompletionSource<string?>();

        process.ErrorDataReceived += (s, e) =>
        {
            if (string.IsNullOrEmpty(e.Data)) return;

            var match = streamBitrateRegex.Match(e.Data);
            if (match.Success)
            {
                var kbps = int.Parse(match.Groups[1].Value);
                tcs.TrySetResult((kbps * 1000).ToString());
                try { process.Kill(); } catch { }
                return;
            }

            match = durationBitrateRegex.Match(e.Data);
            if (match.Success)
            {
                var kbps = int.Parse(match.Groups[1].Value);
                tcs.TrySetResult((kbps * 1000).ToString());
                try { process.Kill(); } catch { }
            }
        };

        process.Start();
        process.BeginErrorReadLine();

        using var cts = new CancellationTokenSource(3000);
        await using (cts.Token.Register(() => { tcs.TrySetResult(null); try { process.Kill(); } catch { } }))
        {
            _ = Task.Run(async () =>
            {
                try { await process.WaitForExitAsync(); }
                catch { }
                tcs.TrySetResult(null);
            });

            return await tcs.Task;
        }
    }

    public async Task<(bool success, string error)> ProcessVideoAsync(
        string inputPath,
        string outputPath,
        WatermarkConfig watermark,
        ProcessingOptions options,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        return await ProcessVideoAsync(inputPath, outputPath, watermark, options, null, progress, ct);
    }

    public async Task<(bool success, string error)> ProcessVideoAsync(
        string inputPath,
        string outputPath,
        WatermarkConfig watermark,
        ProcessingOptions options,
        double? targetDuration,
        IProgress<double>? progress,
        CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);

        if (options.Mode == VideoOutputMode.Transcode)
        {
            return await TranscodeAsync(inputPath, outputPath, options, targetDuration, progress, ct);
        }

        if (options.Mode == VideoOutputMode.ExcelBatch)
        {
            return await ExcelBatchAsync(inputPath, outputPath, targetDuration, progress, ct);
        }

        return await WatermarkAsync(inputPath, outputPath, watermark, options, progress, ct);
    }

    private async Task<(bool success, string error)> TranscodeAsync(
        string inputPath,
        string outputPath,
        ProcessingOptions options,
        double? targetDuration,
        IProgress<double>? progress,
        CancellationToken ct)
    {
        var (width, height, duration) = await GetVideoInfoAsync(inputPath);
        var effectiveTarget = targetDuration ?? 4.0;
        var speedFactor = GetSpeedFactor(duration, effectiveTarget);
        var videoFilters = Build1080pFilters(width, height);
        if (Math.Abs(speedFactor - 1.0) > 0.001)
        {
            videoFilters.Add($"setpts=PTS*{speedFactor.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        }
        videoFilters.Add("fps=30");

        var filters = new List<string>
        {
            $"[0:v]{string.Join(",", videoFilters)}[v]"
        };

        var hasAudio = HasAudioStream(inputPath);
        var hasAudioFilter = false;
        if (Math.Abs(speedFactor - 1.0) > 0.001 && hasAudio)
        {
            filters.Add($"[0:a]{BuildAtempoChain(speedFactor)}[a]");
            hasAudioFilter = true;
        }

        var filterComplex = string.Join(";", filters);
        var filterArg = $"-filter_complex \"{filterComplex}\" -map \"[v]\" {(hasAudioFilter ? "-map \"[a]\" " : (hasAudio ? "-map 0:a? " : ""))}";
        var videoOptions = "-c:v libx264 -b:v 3000k -minrate 3000k -maxrate 3000k -bufsize 3000k -preset fast -x264-params nal-hrd=cbr:force-cfr=1";
        var audioOptions = hasAudio ? "-c:a aac -b:a 128k" : "";

        var args = $"-y -i \"{inputPath}\" {filterArg}{videoOptions} {audioOptions} -f mp4 \"{outputPath}\"";

        return await RunFfmpegWithProgressAsync(args, progress, ct);
    }

    private async Task<(bool success, string error)> ExcelBatchAsync(
        string inputPath,
        string outputPath,
        double? targetDuration,
        IProgress<double>? progress,
        CancellationToken ct)
    {
        if (!targetDuration.HasValue)
            return (false, "Excel 批量模式需要目标时长");

        var (_, _, sourceDuration) = await GetVideoInfoAsync(inputPath);
        if (Math.Abs(sourceDuration - targetDuration.Value) < 0.01)
        {
            try
            {
                File.Copy(inputPath, outputPath, true);
                progress?.Report(1.0);
                return (true, string.Empty);
            }
            catch (Exception ex)
            {
                return (false, $"复制失败: {ex.Message}");
            }
        }

        return await TranscodeKeepSpecsAsync(inputPath, outputPath, sourceDuration, targetDuration.Value, progress, ct);
    }

    private async Task<(bool success, string error)> TranscodeKeepSpecsAsync(
        string inputPath,
        string outputPath,
        double sourceDuration,
        double targetDuration,
        IProgress<double>? progress,
        CancellationToken ct)
    {
        var speedFactor = GetSpeedFactor(sourceDuration, targetDuration);
        var fps = await GetVideoFpsAsync(inputPath);
        var bitrateStr = await GetVideoBitrateAsync(inputPath);
        var hasAudio = HasAudioStream(inputPath);

        var filters = new List<string>
        {
            $"[0:v]setpts=PTS*{speedFactor.ToString(System.Globalization.CultureInfo.InvariantCulture)}[v]"
        };
        if (hasAudio)
        {
            filters.Add($"[0:a]{BuildAtempoChain(speedFactor)}[a]");
        }

        var filterComplex = string.Join(";", filters);
        var filterArg = $"-filter_complex \"{filterComplex}\" -map \"[v]\" {(hasAudio ? "-map \"[a]\" " : "")}";

        var fpsArg = fps > 0 ? $"-r {fps.ToString(System.Globalization.CultureInfo.InvariantCulture)}" : "";
        var bitrateKbps = 3000;
        if (!string.IsNullOrWhiteSpace(bitrateStr) && int.TryParse(bitrateStr, out var br))
        {
            bitrateKbps = br / 1000;
            if (bitrateKbps <= 0) bitrateKbps = 3000;
        }
        var bitrateArg = $"-b:v {bitrateKbps}k -minrate {bitrateKbps}k -maxrate {bitrateKbps}k -bufsize {bitrateKbps}k";

        var codec = await GetVideoCodecAsync(inputPath);
        var encoder = codec switch
        {
            "hevc" or "h265" => "libx265",
            "h264" => "libx264",
            _ => "libx264"
        };

        var videoOptions = $"-c:v {encoder} {bitrateArg} {fpsArg} -preset fast";
        var audioOptions = hasAudio ? "-c:a aac -b:a 128k" : "";

        var args = $"-y -i \"{inputPath}\" {filterArg}{videoOptions} {audioOptions} \"{outputPath}\"";
        return await RunFfmpegWithProgressAsync(args, progress, ct);
    }

    private async Task<double> GetVideoFpsAsync(string videoPath)
    {
        var ffprobePath = _ffmpegPath.Replace("ffmpeg", "ffprobe");
        if (File.Exists(ffprobePath))
        {
            var args = $"-v error -select_streams v:0 -show_entries stream=r_frame_rate -of default=noprint_wrappers=1:nokey=1 \"{videoPath}\"";
            var output = await RunFfprobeAsync(args);
            if (!string.IsNullOrWhiteSpace(output))
            {
                var parts = output.Trim().Split('/');
                if (parts.Length == 2 &&
                    double.TryParse(parts[0], out var num) &&
                    double.TryParse(parts[1], out var den) &&
                    den != 0)
                {
                    return num / den;
                }
            }
        }

        var psi = new ProcessStartInfo(_ffmpegPath, $"-nostdin -i \"{videoPath}\"")
        {
            UseShellExecute = false,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        using var process = new Process { StartInfo = psi };
        var fpsRegex = new Regex(@"Stream #0.*Video:.*?(\d+(?:\.\d+)?)\s*fps");
        var tcs = new TaskCompletionSource<double>();

        process.ErrorDataReceived += (s, e) =>
        {
            if (string.IsNullOrEmpty(e.Data)) return;
            var match = fpsRegex.Match(e.Data);
            if (match.Success)
            {
                if (double.TryParse(match.Groups[1].Value, out var fps))
                {
                    tcs.TrySetResult(fps);
                }
                try { process.Kill(); } catch { }
            }
        };

        process.Start();
        process.BeginErrorReadLine();

        using var cts = new CancellationTokenSource(3000);
        await using (cts.Token.Register(() => { tcs.TrySetResult(0); try { process.Kill(); } catch { } }))
        {
            _ = Task.Run(async () =>
            {
                try { await process.WaitForExitAsync(); }
                catch { }
                tcs.TrySetResult(0);
            });

            return await tcs.Task;
        }
    }

    private async Task<string> GetVideoCodecAsync(string videoPath)
    {
        var ffprobePath = _ffmpegPath.Replace("ffmpeg", "ffprobe");
        if (File.Exists(ffprobePath))
        {
            var args = $"-v error -select_streams v:0 -show_entries stream=codec_name -of default=noprint_wrappers=1:nokey=1 \"{videoPath}\"";
            var output = await RunFfprobeAsync(args);
            if (!string.IsNullOrWhiteSpace(output))
            {
                return output.Trim().ToLowerInvariant();
            }
        }

        var psi = new ProcessStartInfo(_ffmpegPath, $"-nostdin -i \"{videoPath}\"")
        {
            UseShellExecute = false,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        using var process = new Process { StartInfo = psi };
        var codecRegex = new Regex(@"Stream #0.*Video:\s*(\w+)");
        var tcs = new TaskCompletionSource<string>();

        process.ErrorDataReceived += (s, e) =>
        {
            if (string.IsNullOrEmpty(e.Data)) return;
            var match = codecRegex.Match(e.Data);
            if (match.Success)
            {
                tcs.TrySetResult(match.Groups[1].Value.ToLowerInvariant());
                try { process.Kill(); } catch { }
            }
        };

        process.Start();
        process.BeginErrorReadLine();

        using var cts = new CancellationTokenSource(3000);
        await using (cts.Token.Register(() => { tcs.TrySetResult("h264"); try { process.Kill(); } catch { } }))
        {
            _ = Task.Run(async () =>
            {
                try { await process.WaitForExitAsync(); }
                catch { }
                tcs.TrySetResult("h264");
            });

            return await tcs.Task;
        }
    }

    private async Task<(bool success, string error)> WatermarkAsync(
        string inputPath,
        string outputPath,
        WatermarkConfig watermark,
        ProcessingOptions options,
        IProgress<double>? progress,
        CancellationToken ct)
    {
        var hasWatermark = !string.IsNullOrWhiteSpace(watermark.ImagePath) && File.Exists(watermark.ImagePath);
        var (width, height, _) = await GetVideoInfoAsync(inputPath);
        var (filterComplex, hasAudioFilter) = BuildWatermarkFilterComplex(inputPath, watermark, options, hasWatermark, width, height);
        var videoOptions = await BuildVideoOptionsAsync(inputPath, options);
        var audioOptions = BuildAudioOptions(options);
        var formatArg = $"-f {options.OutputFormat}";

        var watermarkInput = hasWatermark ? $"-i \"{watermark.ImagePath}\" " : "";
        var filterArg = !string.IsNullOrEmpty(filterComplex) ? $"-filter_complex \"{filterComplex}\" -map \"[v]\" {(hasAudioFilter ? "-map \"[a]\" " : "-map 0:a? ")}" : "";

        var args = $"-y -i \"{inputPath}\" {watermarkInput}{filterArg}{videoOptions} {audioOptions} {formatArg} \"{outputPath}\"";

        return await RunFfmpegWithProgressAsync(args, progress, ct);
    }

    private (string filterComplex, bool hasAudioFilter) BuildWatermarkFilterComplex(
        string inputPath,
        WatermarkConfig watermark,
        ProcessingOptions options,
        bool hasWatermark,
        int sourceWidth,
        int sourceHeight)
    {
        var filters = new List<string>();
        var lastVideoLabel = "0:v";
        var hasAudioFilter = false;

        if (hasWatermark)
        {
            if (watermark.Position == WatermarkPosition.Tile)
            {
                var wmScale = watermark.Scale > 0 ? watermark.Scale : 1.0;
                filters.Add($"[1:v]scale=iw*{wmScale.ToString(System.Globalization.CultureInfo.InvariantCulture)}:ih*{wmScale.ToString(System.Globalization.CultureInfo.InvariantCulture)}[wm]");
                filters.Add($"[{lastVideoLabel}][wm]overlay=(W-w)/2:(H-h)/2[tmpv]");
                lastVideoLabel = "tmpv";
            }
            else
            {
                var wmScale = watermark.Scale > 0 ? watermark.Scale : 0.3;
                filters.Add($"[1:v]scale=iw*{wmScale.ToString(System.Globalization.CultureInfo.InvariantCulture)}:ih*{wmScale.ToString(System.Globalization.CultureInfo.InvariantCulture)}[wm]");
                var overlay = watermark.Position switch
                {
                    WatermarkPosition.Center => "overlay=(W-w)/2:(H-h)/2",
                    WatermarkPosition.BottomRight => "overlay=W-w-10:H-h-10",
                    WatermarkPosition.TopLeft => "overlay=10:10",
                    WatermarkPosition.Drift => "overlay=x='if(gte(t,0),mod(t*30,W),NAN)':y='H-h-10'",
                    _ => "overlay=(W-w)/2:(H-h)/2"
                };
                filters.Add($"[{lastVideoLabel}][wm]{overlay}[tmpv]");
                lastVideoLabel = "tmpv";
            }
        }

        if (options.EnableCompression)
        {
            var videoFilters = new List<string>();

            if (options.ResolutionWidth.HasValue && options.ResolutionHeight.HasValue)
            {
                videoFilters.Add($"scale={options.ResolutionWidth.Value}:{options.ResolutionHeight.Value}");
            }
            else
            {
                videoFilters.AddRange(Build1080pFilters(sourceWidth, sourceHeight));
            }

            if (options.FrameRate.HasValue)
            {
                videoFilters.Add($"fps={options.FrameRate.Value}");
            }

            if (videoFilters.Count > 0)
            {
                filters.Add($"[{lastVideoLabel}]{string.Join(",", videoFilters)}[v]");
                lastVideoLabel = "v";
            }
            else if (hasWatermark)
            {
                filters.Add($"[{lastVideoLabel}]null[v]");
                lastVideoLabel = "v";
            }
        }
        else if (hasWatermark)
        {
            filters.Add($"[{lastVideoLabel}]null[v]");
            lastVideoLabel = "v";
        }

        return (lastVideoLabel == "v" ? string.Join(";", filters) : string.Empty, hasAudioFilter);
    }

    private async Task<(int width, int height)> GetImageDimensionsAsync(string imagePath)
    {
        if (!File.Exists(imagePath)) return (100, 100);

        var psi = new ProcessStartInfo(_ffmpegPath, $"-nostdin -i \"{imagePath}\"")
        {
            UseShellExecute = false,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        using var process = new Process { StartInfo = psi };
        var sizeRegex = new Regex(@"Stream #0.*Video:.*?(\d+)x(\d+)");
        var tcs = new TaskCompletionSource<(int, int)>();

        process.ErrorDataReceived += (s, e) =>
        {
            if (string.IsNullOrEmpty(e.Data)) return;
            var match = sizeRegex.Match(e.Data);
            if (match.Success)
            {
                var width = int.Parse(match.Groups[1].Value);
                var height = int.Parse(match.Groups[2].Value);
                tcs.TrySetResult((width, height));
                try { process.Kill(); } catch { }
            }
        };

        process.Start();
        process.BeginErrorReadLine();

        using var cts = new CancellationTokenSource(3000);
        await using (cts.Token.Register(() => { tcs.TrySetResult((100, 100)); try { process.Kill(); } catch { } }))
        {
            _ = Task.Run(async () =>
            {
                try { await process.WaitForExitAsync(); }
                catch { }
                tcs.TrySetResult((100, 100));
            });

            return await tcs.Task;
        }
    }

    public async Task<string?> GenerateTiledWatermarkAsync(string watermarkPath, int targetWidth, int targetHeight, CancellationToken ct = default)
    {
        if (!File.Exists(watermarkPath)) return null;
        if (targetWidth <= 0 || targetHeight <= 0) return null;

        var (wmW, wmH) = await GetImageDimensionsAsync(watermarkPath);
        if (wmW <= 0) wmW = 100;
        if (wmH <= 0) wmH = 100;

        var cols = (int)Math.Ceiling((double)targetWidth / wmW);
        var rows = (int)Math.Ceiling((double)targetHeight / wmH);
        if (cols <= 0) cols = 1;
        if (rows <= 0) rows = 1;

        var tempFile = Path.Combine(Path.GetTempPath(), $"TimeMatch_TiledWatermark_{Guid.NewGuid()}.png");
        var args = $"-y -i \"{watermarkPath}\" -filter_complex \"[0:v]loop=loop=-1:size=1,tile=layout={cols}x{rows}[v]\" -map \"[v]\" -frames:v 1 \"{tempFile}\"";

        var (success, error) = await RunFfmpegWithProgressAsync(args, null, ct);
        if (!success)
        {
            try { File.Delete(tempFile); } catch { }
            return null;
        }
        return tempFile;
    }

    private List<string> Build1080pFilters(int width, int height)
    {
        var filters = new List<string>();
        if (width >= height)
        {
            filters.Add("scale=-2:1080");
            filters.Add("pad=1920:1080:(1920-iw)/2:(1080-ih)/2");
        }
        else
        {
            filters.Add("scale=1080:-2");
            filters.Add("pad=1080:1920:(1080-iw)/2:(1920-ih)/2");
        }
        return filters;
    }

    private double GetSpeedFactor(double sourceDuration, double targetDuration)
    {
        if (sourceDuration <= 0 || targetDuration <= 0) return 1.0;
        if (Math.Abs(sourceDuration - targetDuration) < 0.01) return 1.0;
        return targetDuration / sourceDuration;
    }

    private string BuildAtempoChain(double factor)
    {
        const double minAtempo = 0.5;
        const double maxAtempo = 2.0;
        var atempoFactor = 1.0 / factor;

        var parts = new List<string>();
        var remaining = atempoFactor;

        while (remaining < minAtempo)
        {
            parts.Add("atempo=0.5");
            remaining /= 0.5;
        }
        while (remaining > maxAtempo)
        {
            parts.Add("atempo=2.0");
            remaining /= 2.0;
        }

        parts.Add($"atempo={remaining.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        return string.Join(",", parts);
    }

    private bool HasAudioStream(string videoPath)
    {
        try
        {
            var ffprobePath = _ffmpegPath.Replace("ffmpeg", "ffprobe");
            if (File.Exists(ffprobePath))
            {
                var args = $"-v error -select_streams a -show_entries stream=codec_type -of default=noprint_wrappers=1:nokey=1 \"{videoPath}\"";
                var psi = new ProcessStartInfo(ffprobePath, args)
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true
                };
                using var process = new Process { StartInfo = psi };
                process.Start();
                var output = process.StandardOutput.ReadToEnd();
                process.WaitForExit();
                return output.Contains("audio");
            }

            var psi2 = new ProcessStartInfo(_ffmpegPath, $"-nostdin -i \"{videoPath}\"")
            {
                UseShellExecute = false,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using var process2 = new Process { StartInfo = psi2 };
            process2.Start();
            var error = process2.StandardError.ReadToEnd();
            process2.WaitForExit(2000);
            return error.Contains("Stream #0:") && error.Contains("Audio:");
        }
        catch { return false; }
    }

    private async Task<string> BuildVideoOptionsAsync(string inputPath, ProcessingOptions options)
    {
        if (options.EnableCompression)
        {
            var bitrateArg = options.CustomBitrateKbps.HasValue
                ? $" -b:v {options.CustomBitrateKbps.Value}k -maxrate {options.CustomBitrateKbps.Value}k -bufsize {options.CustomBitrateKbps.Value * 2}k"
                : "";
            return $"-c:v {options.VideoCodec} -crf {options.Crf} -preset fast{bitrateArg}";
        }

        return await GetBitrateArgAsync(inputPath, options);
    }

    private string BuildAudioOptions(ProcessingOptions options)
    {
        if (options.EnableCompression)
        {
            return options.AudioCodec.Equals("copy", StringComparison.OrdinalIgnoreCase)
                ? "-c:a copy"
                : $"-c:a {options.AudioCodec} -b:a {options.AudioBitrateKbps}k";
        }
        return "-c:a copy";
    }

    private async Task<string> GetBitrateArgAsync(string videoPath, ProcessingOptions options)
    {
        const int maxBitrateKbps = 50000;

        if (!options.PreserveBitrate || options.CustomBitrateKbps.HasValue)
        {
            var kbps = Math.Min(options.CustomBitrateKbps ?? 5000, maxBitrateKbps);
            return $"-b:v {kbps}k -maxrate {kbps}k -bufsize {kbps * 2}k";
        }

        var bitrate = await GetVideoBitrateAsync(videoPath);
        if (!string.IsNullOrEmpty(bitrate) && int.TryParse(bitrate, out var br))
        {
            var kbps = Math.Min(br / 1000, maxBitrateKbps);
            return $"-b:v {kbps}k -maxrate {kbps}k -bufsize {kbps * 2}k";
        }
        return "-b:v 5000k -maxrate 5000k -bufsize 10000k";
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
        var errorBuilder = new System.Text.StringBuilder();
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
                                 + double.Parse(durMatch.Groups[3].Value);
                }
            }
            else
            {
                var timeMatch = timeRegex.Match(e.Data);
                if (timeMatch.Success && progress != null)
                {
                    var current = int.Parse(timeMatch.Groups[1].Value) * 3600
                                + int.Parse(timeMatch.Groups[2].Value) * 60
                                + double.Parse(timeMatch.Groups[3].Value);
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

    private async Task<string> RunFfprobeAsync(string arguments)
    {
        var ffprobePath = _ffmpegPath.Replace("ffmpeg", "ffprobe");
        if (!File.Exists(ffprobePath))
            return string.Empty;

        var psi = new ProcessStartInfo(ffprobePath, arguments)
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
}
