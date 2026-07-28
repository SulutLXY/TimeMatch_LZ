using System.Collections.Generic;

namespace TimeMatch.Wpf.Models;

/// <summary>
/// license-config.json 根配置。
/// </summary>
public class LicenseConfig
{
    /// <summary>
    /// 授权窗口默认显示的授权码（仅作为提示，不会自动通过验证）。
    /// </summary>
    public string DefaultLicenseCode { get; set; } = string.Empty;

    /// <summary>
    /// 授权码列表。每个授权码可绑定多台机器。
    /// </summary>
    public List<LicenseEntry> Licenses { get; set; } = new();
}

public class LicenseEntry
{
    /// <summary>
    /// 授权码，一码仅对应一台机器。
    /// </summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 已绑定的机器码，一个授权码只能绑定一个机器码。
    /// </summary>
    public string MachineCode { get; set; } = string.Empty;
}

/// <summary>
/// SettingCheck.json 根配置（工具通用配置，当前保留结构）。
/// </summary>
public class SettingCheckConfig
{
    public string Version { get; set; } = string.Empty;

    public string Note { get; set; } = string.Empty;
}
