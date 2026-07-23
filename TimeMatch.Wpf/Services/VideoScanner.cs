using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TimeMatch.Wpf.Models;

namespace TimeMatch.Wpf.Services;

public static class VideoScanner
{
    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".avi", ".mkv", ".mov", ".wmv", ".flv", ".webm", ".m4v",
        ".mpg", ".mpeg", ".ts", ".m2ts", ".vob", ".ogv", ".3gp", ".f4v",
        ".mts", ".divx", ".xvid", ".rm", ".rmvb", ".asf", ".dv", ".qt"
    };

    public static List<VideoEntry> Scan(string folderPath, string[]? extensions = null, IProgress<double>? progress = null)
    {
        var results = new List<VideoEntry>();
        if (!Directory.Exists(folderPath))
            return results;

        var targetExtensions = extensions?.Select(e => e.StartsWith(".") ? e : $".{e}")
                                         .Select(e => e.ToLowerInvariant())
                                         .ToHashSet(StringComparer.OrdinalIgnoreCase)
            ?? VideoExtensions;

        var files = Directory.EnumerateFiles(folderPath, "*.*", SearchOption.AllDirectories)
            .Where(f => targetExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
            .OrderBy(f => f)
            .ToList();

        for (int i = 0; i < files.Count; i++)
        {
            var file = files[i];
            var relativePath = Path.GetRelativePath(folderPath, file);
            results.Add(new VideoEntry
            {
                FileName = Path.GetFileName(file),
                FilePath = file,
                RelativePath = relativePath,
                FileSize = SafeGetFileLength(file)
            });
            progress?.Report((i + 1.0) / files.Count);
        }

        return results;
    }

    private static long SafeGetFileLength(string path)
    {
        try { return new FileInfo(path).Length; }
        catch { return 0; }
    }
}
