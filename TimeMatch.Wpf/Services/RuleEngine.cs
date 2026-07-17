using System;
using System.Collections.Generic;

namespace TimeMatch.Wpf.Services;

public static class RuleEngine
{
    private static readonly Dictionary<string, string[]> Rules = new(StringComparer.OrdinalIgnoreCase)
    {
        ["系统提示"] = new[] { "系统：", "恭喜宿主", "系统倒计时", "每日签到", "系统提示", "OS", "警告", "任务完成", "奖励", "修为", "功法" },
        ["威亚"] = new[] { "威亚", "吊威亚", "钢丝" }
    };

    public static string? Classify(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        var lower = text.ToLowerInvariant();
        foreach (var (category, keywords) in Rules)
        {
            foreach (var keyword in keywords)
            {
                if (lower.Contains(keyword.ToLowerInvariant()))
                    return category;
            }
        }

        return null;
    }
}
