using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using TimeMatch.Wpf.Models;

namespace TimeMatch.Wpf.Services;

public static class CategoryLibraryManager
{
    private static readonly string LibraryDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "TimeMatch");

    private static readonly string LibraryPath = Path.Combine(LibraryDir, "category-library.json");

    public static CategoryLibrary Load()
    {
        if (!File.Exists(LibraryPath))
        {
            var defaultPath = GetDefaultLibraryPath();
            if (!string.IsNullOrEmpty(defaultPath) && File.Exists(defaultPath))
            {
                try
                {
                    Directory.CreateDirectory(LibraryDir);
                    File.Copy(defaultPath, LibraryPath, overwrite: false);
                    var json = File.ReadAllText(LibraryPath);
                    var library = JsonSerializer.Deserialize<CategoryLibrary>(json);
                    if (library != null)
                        return library;
                }
                catch { }
            }

            var defaultLibrary = CreateDefaultLibrary();
            Save(defaultLibrary);
            return defaultLibrary;
        }

        try
        {
            var json = File.ReadAllText(LibraryPath);
            var library = JsonSerializer.Deserialize<CategoryLibrary>(json);
            if (library != null)
                return library;
        }
        catch { }

        return CreateDefaultLibrary();
    }

    public static void Save(CategoryLibrary library)
    {
        try
        {
            Directory.CreateDirectory(LibraryDir);
            var json = JsonSerializer.Serialize(library, new JsonSerializerOptions
            {
                WriteIndented = true
            });
            File.WriteAllText(LibraryPath, json);
        }
        catch
        {
            // 忽略保存失败
        }
    }

    private static string? GetDefaultLibraryPath()
    {
        try
        {
            var appDir = AppContext.BaseDirectory;
            if (string.IsNullOrEmpty(appDir))
                return null;
            return Path.Combine(appDir, "Assets", "default-category-library.json");
        }
        catch
        {
            return null;
        }
    }

    private static CategoryLibrary CreateDefaultLibrary()
    {
        return new CategoryLibrary
        {
            L1Rules = new List<L1Rule>
            {
                new()
                {
                    Name = "系统提示",
                    Keywords = new List<string> { "系统：", "恭喜宿主", "系统倒计时", "每日签到", "系统提示", "OS", "警告", "任务完成", "奖励", "修为", "功法" }
                },
                new()
                {
                    Name = "威亚",
                    Keywords = new List<string> { "威亚", "吊威亚", "钢丝" }
                }
            },
            L2Categories = new List<L2Category>()
        };
    }
}
