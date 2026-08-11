using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using TimeMatch.Wpf.Models;

namespace TimeMatch.Wpf.Services;

public class LicenseService
{
    private readonly string _configPath;
    private readonly string? _fallbackJsonPath;

    /// <summary>
    /// 默认使用二进制授权配置文件（Assets/license-config.bin）。
    /// 若二进制文件不存在，可回退读取原始 JSON（仅作为调试/参考）。
    /// </summary>
    public LicenseService()
    {
        var baseDir = AppContext.BaseDirectory;
        _configPath = Path.Combine(baseDir, "Assets", "license-config.bin");
        _fallbackJsonPath = Path.Combine(baseDir, "Assets", "license-config.json");
    }

    public LicenseService(string configPath)
    {
        _configPath = configPath;
    }

    public LicenseService(string configPath, string? fallbackJsonPath)
    {
        _configPath = configPath;
        _fallbackJsonPath = fallbackJsonPath;
    }

    public LicenseConfig? LoadConfig()
    {
        // 优先读取二进制授权文件
        if (File.Exists(_configPath))
        {
            try
            {
                return LoadBinaryConfig(_configPath);
            }
            catch (Exception ex)
            {
                // 二进制读取失败，若存在 JSON 回退则尝试 JSON
                if (!string.IsNullOrEmpty(_fallbackJsonPath) && File.Exists(_fallbackJsonPath))
                {
                    try
                    {
                        return LoadJsonConfig(_fallbackJsonPath);
                    }
                    catch { }
                }

                throw new InvalidOperationException($"无法读取授权配置文件：{_configPath}", ex);
            }
        }

        // 二进制不存在时，允许回退读取 JSON（开发/调试场景）
        if (!string.IsNullOrEmpty(_fallbackJsonPath) && File.Exists(_fallbackJsonPath))
        {
            try
            {
                return LoadJsonConfig(_fallbackJsonPath);
            }
            catch
            {
                return null;
            }
        }

        return null;
    }

    private static LicenseConfig LoadJsonConfig(string path)
    {
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<LicenseConfig>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        }) ?? throw new InvalidOperationException("授权 JSON 内容为空或格式不正确");
    }

    /// <summary>
    /// 读取二进制授权文件并还原为 LicenseConfig。
    /// 文件格式：
    /// [0..3]   魔数 "TMLC" (4 bytes)
    /// [4]      版本 1 (1 byte)
    /// [5..8]   内容长度 N (4 bytes, little-endian int)
    /// [9..12]  CRC32 (4 bytes, little-endian uint)
    /// [13..13+N-1] JSON UTF-8 bytes
    /// </summary>
    private static LicenseConfig LoadBinaryConfig(string path)
    {
        var bytes = File.ReadAllBytes(path);

        if (bytes.Length < 13)
            throw new InvalidOperationException("授权文件过短，可能已损坏");

        // 魔数
        var magic = Encoding.ASCII.GetString(bytes, 0, 4);
        if (magic != "TMLC")
            throw new InvalidOperationException($"授权文件魔数不匹配：{magic}");

        // 版本
        var version = bytes[4];
        if (version != 1)
            throw new InvalidOperationException($"不支持的授权文件版本：{version}");

        // 内容长度
        var contentLength = BitConverter.ToInt32(bytes, 5);
        if (contentLength < 0 || 13 + contentLength > bytes.Length)
            throw new InvalidOperationException($"授权文件内容长度异常：{contentLength}");

        // CRC32
        var storedCrc = BitConverter.ToUInt32(bytes, 9);
        var computedCrc = Crc32.Compute(bytes, 13, contentLength);
        if (storedCrc != computedCrc)
            throw new InvalidOperationException($"授权文件校验失败：CRC32 不匹配（存储 {storedCrc:X8}，计算 {computedCrc:X8}）");

        // 解码 JSON
        var json = Encoding.UTF8.GetString(bytes, 13, contentLength);
        var config = JsonSerializer.Deserialize<LicenseConfig>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });

        if (config == null)
            throw new InvalidOperationException("授权文件解码后的 JSON 内容为空");

        return config;
    }

    /// <summary>
    /// 本地验证：检查当前机器码是否在授权表中。
    /// </summary>
    public LicenseVerifyResult VerifyLocal(string? inputLicenseCode = null)
    {
        LicenseConfig? config;
        try
        {
            config = LoadConfig();
        }
        catch (Exception ex)
        {
            return LicenseVerifyResult.Fail($"读取授权配置失败：{ex.Message}");
        }

        if (config == null)
        {
            return LicenseVerifyResult.Fail("未找到授权配置文件（Assets/license-config.bin）");
        }

        var currentMachineCode = MachineCodeService.GetMachineCode();
        if (string.IsNullOrEmpty(currentMachineCode))
        {
            return LicenseVerifyResult.Fail("无法获取本机机器码");
        }

        var licenses = config.Licenses ?? new System.Collections.Generic.List<LicenseEntry>();

        // 如果用户输入了授权码，必须同时满足：授权码存在 + 当前机器码与该授权码绑定
        if (!string.IsNullOrWhiteSpace(inputLicenseCode))
        {
            var normalizedInput = inputLicenseCode.Trim();
            var matched = licenses.FirstOrDefault(l =>
                !string.IsNullOrWhiteSpace(l.Code) &&
                l.Code.Equals(normalizedInput, StringComparison.OrdinalIgnoreCase));

            if (matched == null)
            {
                return LicenseVerifyResult.Fail($"授权码不存在：{normalizedInput}");
            }

            var boundMachineCode = MachineCodeService.Normalize(matched.MachineCode);
            if (!boundMachineCode.Equals(currentMachineCode, StringComparison.OrdinalIgnoreCase))
            {
                return LicenseVerifyResult.Fail($"授权码 {normalizedInput} 未绑定本机机器码，请联系管理员将以下机器码加入配置：\n{currentMachineCode}");
            }

            return LicenseVerifyResult.Success(matched.Code, currentMachineCode);
        }

        // 未输入授权码：检查任意授权码是否已绑定当前机器
        foreach (var license in licenses)
        {
            if (string.IsNullOrWhiteSpace(license.Code))
                continue;

            var boundMachineCode = MachineCodeService.Normalize(license.MachineCode);
            if (boundMachineCode.Equals(currentMachineCode, StringComparison.OrdinalIgnoreCase))
            {
                return LicenseVerifyResult.Success(license.Code, currentMachineCode);
            }
        }

        return LicenseVerifyResult.Fail($"本机机器码未授权：{currentMachineCode}");
    }

    public string GetDefaultLicenseCode()
    {
        return LoadConfig()?.DefaultLicenseCode ?? string.Empty;
    }
}

public class LicenseVerifyResult
{
    public bool IsValid { get; }

    public string Message { get; }

    public string? LicenseCode { get; }

    public string? MachineCode { get; }

    private LicenseVerifyResult(bool isValid, string message, string? licenseCode, string? machineCode)
    {
        IsValid = isValid;
        Message = message;
        LicenseCode = licenseCode;
        MachineCode = machineCode;
    }

    public static LicenseVerifyResult Success(string licenseCode, string machineCode)
    {
        return new LicenseVerifyResult(true, "授权验证通过", licenseCode, machineCode);
    }

    public static LicenseVerifyResult Fail(string message)
    {
        return new LicenseVerifyResult(false, message, null, null);
    }
}

/// <summary>
/// 标准 CRC32 实现（IEEE 802.3），用于二进制授权文件校验。
/// </summary>
public static class Crc32
{
    private static readonly uint[] Table = new uint[256];
    private const uint Polynomial = 0xEDB88320u;

    static Crc32()
    {
        for (uint i = 0; i < 256; i++)
        {
            uint crc = i;
            for (int j = 0; j < 8; j++)
            {
                crc = (crc & 1) == 1
                    ? Polynomial ^ (crc >> 1)
                    : crc >> 1;
            }
            Table[i] = crc;
        }
    }

    public static uint Compute(byte[] data, int offset, int length)
    {
        uint crc = 0xFFFFFFFFu;
        for (int i = 0; i < length; i++)
        {
            crc = Table[(crc ^ data[offset + i]) & 0xFF] ^ (crc >> 8);
        }
        return crc ^ 0xFFFFFFFFu;
    }

    public static uint Compute(byte[] data)
    {
        return Compute(data, 0, data.Length);
    }
}
