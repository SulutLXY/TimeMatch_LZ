using System;
using System.Linq;
using System.Management;

namespace TimeMatch.Wpf.Services;

public static class MachineCodeService
{
    /// <summary>
    /// 获取当前机器码（基于主硬盘序列号）。
    /// 返回结果已做标准化：移除非字母数字字符，统一大写。
    /// </summary>
    public static string GetMachineCode()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT * FROM Win32_DiskDrive");
            foreach (ManagementObject drive in searcher.Get())
            {
                var serial = drive["SerialNumber"]?.ToString()?.Trim();
                if (!string.IsNullOrWhiteSpace(serial))
                {
                    return Normalize(serial);
                }
            }
        }
        catch { }

        return string.Empty;
    }

    /// <summary>
    /// 标准化机器码：去掉空格、下划线、横杠等非字母数字字符，统一转大写。
    /// </summary>
    public static string Normalize(string code)
    {
        if (string.IsNullOrWhiteSpace(code))
            return string.Empty;

        var cleaned = new string(code.Where(char.IsLetterOrDigit).ToArray());
        return cleaned.ToUpperInvariant();
    }
}
