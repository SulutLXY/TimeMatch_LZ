using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using TimeMatch.Wpf.Models;

namespace TimeMatch.Wpf.Services;

public class LicenseService
{
    private readonly string _configPath;

    public LicenseService()
    {
        _configPath = Path.Combine(AppContext.BaseDirectory, "Assets", "license-config.json");
    }

    public LicenseService(string configPath)
    {
        _configPath = configPath;
    }

    public LicenseConfig? LoadConfig()
    {
        if (!File.Exists(_configPath))
            return null;

        try
        {
            var json = File.ReadAllText(_configPath);
            return JsonSerializer.Deserialize<LicenseConfig>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 本地验证：检查当前机器码是否在授权表中。
    /// </summary>
    public LicenseVerifyResult VerifyLocal(string? inputLicenseCode = null)
    {
        var config = LoadConfig();
        if (config == null)
        {
            return LicenseVerifyResult.Fail("未找到授权配置文件（Assets/license-config.json）");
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
