using System;
using System.IO;
using System.Linq;
using TimeMatch.Wpf.Models;
using TimeMatch.Wpf.Services;

namespace TimeMatch.Wpf.IntegrationTests;

class Program
{
    static int Main(string[] args)
    {
        var testDataDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "TestData");
        testDataDir = Path.GetFullPath(testDataDir);
        var videoDir = Path.Combine(testDataDir, "videos");
        var tableFile = Path.Combine(testDataDir, "table.xlsx");
        var outputDir = Path.Combine(testDataDir, "output");

        Console.WriteLine($"测试数据目录: {testDataDir}");

        try
        {
            Directory.CreateDirectory(outputDir);

            TestVideoInfoService(videoDir);
            TestTableReader(tableFile);
            TestMatcher(videoDir, tableFile, outputDir);
            TestTableOnly(tableFile, outputDir);
            TestVideoOnly(videoDir, outputDir);
            TestClassifierWithoutApiKey(tableFile).GetAwaiter().GetResult();

            Console.WriteLine("\n所有测试通过！");
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"\n测试失败: {ex.Message}");
            Console.WriteLine(ex.StackTrace);
            return 1;
        }
    }

    static void TestVideoInfoService(string videoDir)
    {
        Console.WriteLine("\n[测试] VideoInfoService 读取视频信息");
        var videoFile = Directory.GetFiles(videoDir, "*.mp4").First();
        var info = VideoInfoService.ReadInfo(videoFile);

        Console.WriteLine($"  文件: {info.FileName}");
        Console.WriteLine($"  时长: {info.DurationSeconds}s ({info.FormattedDuration})");
        Console.WriteLine($"  分辨率: {info.Resolution}");
        Console.WriteLine($"  状态: {info.ReadStatus}");

        if (!info.DurationSeconds.HasValue)
            throw new Exception("未读取到视频时长");
        if (string.IsNullOrEmpty(info.Resolution))
            throw new Exception("未读取到视频分辨率");
        if (info.ReadStatus != "正常")
            throw new Exception($"读取状态异常: {info.ReadStatus}");
    }

    static void TestTableReader(string tableFile)
    {
        Console.WriteLine("\n[测试] TableReader 读取表格");
        var (rows, mapper) = TableReader.Read(tableFile);

        Console.WriteLine($"  表格行数: {rows.Count}");
        Console.WriteLine($"  映射列: {string.Join(", ", mapper.Mapping.Select(x => $"{x.Key}={x.Value}"))}");
        Console.WriteLine($"  额外列: {string.Join(", ", mapper.ExtraColumns)}");

        if (rows.Count != 4)
            throw new Exception($"表格行数应为4，实际{rows.Count}");
        if (!mapper.Mapping.ContainsKey("video_id"))
            throw new Exception("未识别视频编号列");
        if (!mapper.Mapping.ContainsKey("requirement"))
            throw new Exception("未识别修改要求列");
    }

    static void TestMatcher(string videoDir, string tableFile, string outputDir)
    {
        Console.WriteLine("\n[测试] Matcher 视频+表格匹配");
        var (tableRows, mapper) = TableReader.Read(tableFile);
        var (results, stats) = Matcher.MatchVideosWithTable(videoDir, tableRows, mapper);

        Console.WriteLine($"  总视频: {stats.TotalVideos}");
        Console.WriteLine($"  匹配: {stats.TableMatched}");
        Console.WriteLine($"  新增: {stats.NewAdded}");
        Console.WriteLine($"  缺失: {stats.VideoMissing}");
        Console.WriteLine($"  结果数: {results.Count}");

        if (stats.TotalVideos != 3)
            throw new Exception($"视频数量应为3，实际{stats.TotalVideos}");
        if (stats.TableMatched != 3)
            throw new Exception($"匹配数量应为3，实际{stats.TableMatched}");
        if (stats.VideoMissing != 1)
            throw new Exception($"缺失数量应为1，实际{stats.VideoMissing}");
        if (stats.NewAdded != 0)
            throw new Exception($"新增数量应为0，实际{stats.NewAdded}");

        var outputFile = Path.Combine(outputDir, "match_test.xlsx");
        OutputWriter.WriteExcel(results, outputFile, mapper.ExtraColumns);
        Console.WriteLine($"  输出: {outputFile}");

        if (!File.Exists(outputFile))
            throw new Exception("Excel 输出文件未生成");
    }

    static void TestTableOnly(string tableFile, string outputDir)
    {
        Console.WriteLine("\n[测试] Matcher 仅表格模式");
        var (tableRows, mapper) = TableReader.Read(tableFile);
        var results = Matcher.BuildFromTableOnly(tableRows, mapper);

        Console.WriteLine($"  结果数: {results.Count}");
        if (results.Count != 4)
            throw new Exception($"结果数应为4，实际{results.Count}");

        var outputFile = Path.Combine(outputDir, "table_only_test.xlsx");
        OutputWriter.WriteExcel(results, outputFile, mapper.ExtraColumns);
        Console.WriteLine($"  输出: {outputFile}");
    }

    static async System.Threading.Tasks.Task TestClassifierWithoutApiKey(string tableFile)
    {
        Console.WriteLine("\n[测试] Classifier 无 API Key 时的兜底分类");
        var (tableRows, mapper) = TableReader.Read(tableFile);
        var results = Matcher.BuildFromTableOnly(tableRows, mapper);

        await Classifier.ClassifyAsync(results, string.Empty);

        foreach (var r in results)
        {
            Console.WriteLine($"  {r.FileName}: {r.Category} ({r.CategoryLevel}) - {r.ClassificationReason}");
        }

        var allCategorized = results.All(r => !string.IsNullOrEmpty(r.CategoryLevel));
        if (!allCategorized)
            throw new Exception("存在未分类行");
    }

    static void TestVideoOnly(string videoDir, string outputDir)
    {
        Console.WriteLine("\n[测试] Matcher 仅视频模式");
        var results = Matcher.BuildFromVideosOnly(videoDir);

        Console.WriteLine($"  结果数: {results.Count}");
        if (results.Count != 3)
            throw new Exception($"结果数应为3，实际{results.Count}");

        var outputFile = Path.Combine(outputDir, "video_only_test.xlsx");
        OutputWriter.WriteExcel(results, outputFile, new System.Collections.Generic.List<string>());
        Console.WriteLine($"  输出: {outputFile}");
    }
}
