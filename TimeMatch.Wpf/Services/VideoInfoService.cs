using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using TimeMatch.Wpf.Models;

namespace TimeMatch.Wpf.Services;

public static class VideoInfoService
{
    public static VideoEntry ReadInfo(string filePath)
    {
        var entry = new VideoEntry
        {
            FileName = Path.GetFileName(filePath),
            FilePath = filePath
        };

        var ffprobePath = GetFfprobePath();
        if (!File.Exists(ffprobePath))
        {
            entry.ReadStatus = "未找到 ffprobe";
            return entry;
        }

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = ffprobePath,
                Arguments = $"-v error -show_format -show_streams -of json \"{filePath}\"",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
                StandardErrorEncoding = System.Text.Encoding.UTF8
            };

            using var process = Process.Start(psi);
            if (process == null)
            {
                entry.ReadStatus = "无法启动 ffprobe";
                return entry;
            }

            string stdout = process.StandardOutput.ReadToEnd();
            string stderr = process.StandardError.ReadToEnd();
            process.WaitForExit();

            if (process.ExitCode != 0)
            {
                entry.ReadStatus = $"ffprobe 错误: {stderr.Trim()}";
                return entry;
            }

            var probe = JsonSerializer.Deserialize<FfprobeOutput>(stdout);
            if (probe == null)
            {
                entry.ReadStatus = "无法解析 ffprobe 输出";
                return entry;
            }

            ApplyProbeInfo(entry, probe);
        }
        catch (Exception ex)
        {
            entry.ReadStatus = $"读取异常: {ex.Message}";
        }

        return entry;
    }

    public static Task<VideoEntry> ReadInfoAsync(string filePath)
    {
        return Task.Run(() => ReadInfo(filePath));
    }

    public static async Task<(int Width, int Height, double Duration)> GetDimensionsAndDurationAsync(string filePath)
    {
        var entry = await ReadInfoAsync(filePath);
        return (entry.Width ?? 0, entry.Height ?? 0, entry.DurationSeconds ?? 0);
    }

    private static void ApplyProbeInfo(VideoEntry entry, FfprobeOutput probe)
    {
        // Duration from format
        if (probe.Format?.Duration is double formatDuration && formatDuration > 0)
        {
            entry.DurationSeconds = DurationRounding.Round(formatDuration);
        }
        else if (probe.Streams?.FirstOrDefault(s => s.Duration > 0)?.Duration is double streamDuration)
        {
            entry.DurationSeconds = DurationRounding.Round(streamDuration);
        }

        if (entry.DurationSeconds.HasValue)
        {
            entry.FormattedDuration = FormatDuration(entry.DurationSeconds.Value);
        }
        else
        {
            entry.ReadStatus = "无法获取时长";
        }

        // Resolution from first video stream
        var videoStream = probe.Streams?.FirstOrDefault(s => s.CodecType == "video");
        if (videoStream != null)
        {
            entry.Width = videoStream.Width;
            entry.Height = videoStream.Height;
            if (entry.Width > 0 && entry.Height > 0)
            {
                entry.Resolution = $"{entry.Width}x{entry.Height}";
            }
        }

        if (string.IsNullOrEmpty(entry.Resolution))
        {
            entry.ReadStatus = string.IsNullOrEmpty(entry.ReadStatus)
                ? "无法获取分辨率"
                : entry.ReadStatus;
        }
    }

    private static string GetFfprobePath()
    {
        var embedded = Path.Combine(AppContext.BaseDirectory, "tools", "ffprobe.exe");
        if (File.Exists(embedded))
            return embedded;

        return "ffprobe";
    }

    private static string FormatDuration(double totalSeconds)
    {
        var ts = TimeSpan.FromSeconds(totalSeconds);
        return $"{ts.Hours:D2}:{ts.Minutes:D2}:{ts.Seconds:D2}";
    }
}

public class FfprobeOutput
{
    [JsonPropertyName("format")]
    public FfprobeFormat? Format { get; set; }

    [JsonPropertyName("streams")]
    public List<FfprobeStream>? Streams { get; set; }
}

public class FfprobeFormat
{
    [JsonPropertyName("duration")]
    [JsonConverter(typeof(FlexibleDoubleConverter))]
    public double Duration { get; set; }
}

public class FfprobeStream
{
    [JsonPropertyName("codec_type")]
    public string CodecType { get; set; } = string.Empty;

    [JsonPropertyName("width")]
    public int Width { get; set; }

    [JsonPropertyName("height")]
    public int Height { get; set; }

    [JsonPropertyName("duration")]
    [JsonConverter(typeof(FlexibleDoubleConverter))]
    public double Duration { get; set; }
}

public class FlexibleDoubleConverter : JsonConverter<double>
{
    public override double Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return reader.TokenType switch
        {
            JsonTokenType.Number => reader.GetDouble(),
            JsonTokenType.String => double.TryParse(reader.GetString(), out var d) ? d : 0,
            _ => 0
        };
    }

    public override void Write(Utf8JsonWriter writer, double value, JsonSerializerOptions options)
    {
        writer.WriteNumberValue(value);
    }
}
