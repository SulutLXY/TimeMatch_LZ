# TimeMatch 授权验证系统开发方案

> 版本：1.0  
> 目标：为 TimeMatch 增加机器码绑定的授权验证机制，支持本地授权表验证，后续可扩展为联网授权。  
> 状态：第一步（本地授权表验证）已实现，待测试；联网授权待后续开发。

---

## 1. 背景与目标

### 1.1 背景

TimeMatch 当前无授权保护，任何拿到安装包的人都可以直接使用。为了控制软件分发范围，需要引入授权验证机制。

### 1.2 目标

- 启动时必须验证授权，未授权无法进入主界面。
- 采用“一机一号”或“一码多机”的绑定方式。
- 机器码基于硬盘序列号生成，稳定性较好。
- 授权表独立维护，便于小范围内部手动管理。
- 当前先实现本地授权表验证，联网授权作为后续扩展。

---

## 2. 总体架构

```text
┌─────────────────┐      读取          ┌─────────────────────────┐
│   TimeMatch.exe │ ◄────────────────► │ Assets/license-config.json│
│  (含授权验证)   │                    │    （本地授权表）        │
└─────────────────┘                    └─────────────────────────┘
```

启动流程：

1. 程序启动。
2. 读取本地授权表 `Assets/license-config.json`。
3. 获取本机硬盘序列号，标准化为机器码。
4. 检查机器码是否在授权表中：
   - 在 → 进入主界面。
   - 不在 → 弹出授权窗口，要求输入授权码。
5. 用户输入授权码后，再次校验该授权码是否绑定当前机器码。
6. 校验通过进入主界面，失败则退出。

---

## 3. 关键技术点

### 3.1 机器码生成

- 使用 WMI 读取主硬盘序列号：`Win32_DiskDrive.SerialNumber`。
- 标准化处理：去掉空格、下划线、横杠、点等非字母数字字符，统一转大写。
- 当前采用单一硬盘序列号；后续如需更严格，可扩展为“硬盘序列号 + 主板 ID”组合后 MD5。

### 3.2 授权表结构

文件位置：`TimeMatch.Wpf/Assets/license-config.json`

发布后会通过 `CopyToOutputDirectory=PreserveNewest` 复制到安装目录 `Assets/` 下。

```json
{
  "defaultLicenseCode": "A1B2-C3D4-E5F6",
  "licenses": [
    {
      "code": "A1B2-C3D4-E5F6",
      "machineCode": "383332313039313650C68E0932353233"
    }
  ]
}
```

字段说明：

| 字段 | 说明 |
|------|------|
| `defaultLicenseCode` | 授权窗口默认填充的授权码，仅作提示，不会自动通过验证。 |
| `licenses` | 授权码列表，**一个授权码只能绑定一台机器**。 |
| `licenses[].code` | 授权码。 |
| `licenses[].machineCode` | 该授权码已绑定的机器码。 |

### 3.3 授权验证服务

- `Services/MachineCodeService.cs`：获取并标准化机器码。
- `Services/LicenseService.cs`：读取授权表并执行本地校验。
- `ViewModels/LicenseViewModel.cs`：授权窗口视图模型。
- `LicenseWindow.xaml/.cs`：授权输入窗口。
- `App.xaml.cs`：启动流程入口，先校验授权再打开主窗口。

### 3.4 启动流程代码要点

```csharp
protected override void OnStartup(StartupEventArgs e)
{
    base.OnStartup(e);

    var licenseService = new LicenseService();
    var result = licenseService.VerifyLocal(); // 无输入，检查机器码是否在白名单

    if (!result.IsValid)
    {
        var viewModel = new LicenseViewModel(licenseService);
        var licenseWindow = new LicenseWindow(viewModel);

        if (licenseWindow.ShowDialog() != true)
        {
            Shutdown();
            return;
        }
    }

    var mainWindow = new MainWindow();
    mainWindow.Show();
}
```

---

## 4. 分阶段实现计划

### 阶段一：本地授权表验证（已完成）

| 序号 | 任务 | 状态 | 关键文件 |
|------|------|------|----------|
| 1.1 | 新增独立授权配置文件 `Assets/license-config.json` | ✅ 完成 | `TimeMatch.Wpf/Assets/license-config.json` |
| 1.2 | 恢复 `SettingCheck.json` 为工具通用配置 | ✅ 完成 | `TimeMatch.Wpf/Assets/SettingCheck.json` |
| 1.3 | 新增机器码获取服务 | ✅ 完成 | `Services/MachineCodeService.cs` |
| 1.4 | 新增授权验证服务 | ✅ 完成 | `Services/LicenseService.cs` |
| 1.5 | 新增授权数据模型 | ✅ 完成 | `Models/LicenseConfig.cs` |
| 1.6 | 新增授权窗口及视图模型 | ✅ 完成 | `LicenseWindow.xaml/.cs`, `ViewModels/LicenseViewModel.cs` |
| 1.7 | 修改启动流程：先授权后主界面 | ✅ 完成 | `App.xaml`, `App.xaml.cs` |
| 1.8 | 添加 `System.Management` 引用 | ✅ 完成 | `TimeMatch.Wpf.csproj` |
| 1.9 | 更新 README 文档 | ✅ 完成 | `README.md` |
| 1.10 | 编译并打包测试 | ✅ 完成 | `installer/TimeMatch_Setup_1.0.6.exe` |

### 阶段二：联网授权验证（待开发）

| 序号 | 任务 | 状态 | 关键文件/技术 |
|------|------|------|---------------|
| 2.1 | 七牛云读写服务 | ⏳ 待开发 | `Services/QiniuService.cs`，七牛云 C# SDK 或 HTTP 接口 |
| 2.2 | 远程授权库结构定义 | ⏳ 待开发 | 七牛云公开 JSON，结构类似 `{ "授权码": "机器码" }` |
| 2.3 | 首次激活流程 | ⏳ 待开发 | 输入授权码 → 下载 JSON → 写入机器码 → 上传 JSON |
| 2.4 | 后续启动校验流程 | ⏳ 待开发 | 读取本地缓存授权码 → 联网拉取 JSON → 校验机器码 |
| 2.5 | 本地缓存持久化 | ⏳ 待开发 | `%APPDATA%\TimeMatch\license.json` |
| 2.6 | 配置切换：本地/联网模式 | ⏳ 待开发 | 可在 `license-config.json` 或独立配置中增加 `mode` 字段 |

### 阶段三：安全增强（可选，待评估）

| 序号 | 任务 | 状态 | 说明 |
|------|------|------|------|
| 3.1 | 后端 API 代理写入 | ⏳ 待评估 | 避免 AccessKey/SecretKey 内置客户端，七牛云改为只读。 |
| 3.2 | RSA 签名本地缓存 | ⏳ 待评估 | 防止用户篡改本地 `license.json`。 |
| 3.3 | 短期离线缓存 | ⏳ 待评估 | 验证成功后允许一定时间内离线使用。 |
| 3.4 | 加密本地缓存 | ⏳ 待评估 | 对本地授权缓存加密存储。 |
| 3.5 | 多硬件信息绑定 | ⏳ 待评估 | 硬盘 + 主板 + CPU 等组合，提高绑定严格度。 |

---

## 5. 文件清单

### 新增文件

| 文件 | 说明 |
|------|------|
| `TimeMatch.Wpf/Assets/license-config.json` | 本地授权表 |
| `TimeMatch.Wpf/Models/LicenseConfig.cs` | 授权配置数据模型 |
| `TimeMatch.Wpf/Services/MachineCodeService.cs` | 机器码读取与标准化 |
| `TimeMatch.Wpf/Services/LicenseService.cs` | 本地授权校验逻辑 |
| `TimeMatch.Wpf/ViewModels/LicenseViewModel.cs` | 授权窗口视图模型 |
| `TimeMatch.Wpf/LicenseWindow.xaml` | 授权窗口 XAML |
| `TimeMatch.Wpf/LicenseWindow.xaml.cs` | 授权窗口代码 behind |

### 修改文件

| 文件 | 说明 |
|------|------|
| `TimeMatch.Wpf/TimeMatch.Wpf.csproj` | 添加 `System.Management` 引用及 `license-config.json` 内容复制 |
| `TimeMatch.Wpf/App.xaml` | 移除 `StartupUri="MainWindow.xaml"` |
| `TimeMatch.Wpf/App.xaml.cs` | 启动流程改为先授权验证 |
| `TimeMatch.Wpf/Assets/SettingCheck.json` | 恢复为工具通用配置 |
| `README.md` | 增加授权验证配置说明 |

---

## 6. 操作手册

### 6.1 如何获取本机机器码

在 PowerShell 中执行：

```powershell
Get-WmiObject -Class Win32_DiskDrive | Select-Object -First 1 Model, SerialNumber
```

示例输出：

```text
Model             SerialNumber
-----             ------------
BIWIN M350 2000GB 3833_3231_3039_3136_50C6_8E09_3235_3233.
```

标准化：去掉 `_`、空格、`.` 等非字母数字字符，转大写：

```text
383332313039313650C68E0932353233
```

### 6.2 如何给新同事授权

1. 让同事执行 6.1 步骤，把标准化后的机器码发给你。
2. 打开 `TimeMatch.Wpf/Assets/license-config.json`。
3. 在对应授权码的 `machineCodes` 中追加该机器码。
4. 重新执行 `build-installer.ps1` 打包。
5. 分发新的安装包。

### 6.3 如何测试授权流程

1. 安装打包后的 `TimeMatch_Setup_1.0.6.exe`。
2. 如果本机机器码已在 `license-config.json` 中，启动后应直接进入主界面。
3. 如果本机机器码不在白名单中，启动后应弹出授权窗口。
4. 输入错误的授权码，应提示授权失败。
5. 输入正确的授权码但该码未绑定本机机器码，应提示需要管理员加入机器码，并显示本机机器码。
6. 输入正确的授权码且该码已绑定本机机器码，应进入主界面。

---

## 7. 风险与注意事项

### 当前风险

1. **配置文件可被替换**：用户可以用自己的 `license-config.json` 替换安装目录下的文件来绕过验证。
   - 缓解：后续通过 RSA 签名或联网验证解决。
2. **机器码单一**：仅依赖硬盘序列号，换硬盘后需要重新授权。
   - 缓解：这是设计取舍，当前小范围使用可接受。
3. **无离线缓存**：每次启动都读取本地文件，无网络要求，但也意味着无防篡改校验。

### 开发注意事项

1. `System.Management` 需要在 `.csproj` 中显式引用。
2. `license-config.json` 必须设置 `CopyToOutputDirectory=PreserveNewest`，否则安装包中不会包含。
3. 修改授权表后必须重新打包，仅修改源码不打包不会生效。
4. 授权窗口关闭（取消/按 X）必须调用 `Shutdown()`，否则程序可能仍然后台运行。

---

## 8. 后续开发建议

### 8.1 联网授权实现思路

1. 在 `license-config.json` 中增加 `mode` 字段：`LocalOnly` / `Online`。
2. 新增 `QiniuService`：
   - `DownloadAsync()`：从七牛云公开 URL 下载 `licenses.json`。
   - `UploadAsync()`：使用 AccessKey/SecretKey 上传覆盖 `licenses.json`。
3. 在 `LicenseService` 中根据 `mode` 选择验证方式：
   - `LocalOnly`：保持当前逻辑。
   - `Online`：联网下载授权库，执行首次激活或后续校验。
4. 首次激活流程：
   - 用户输入授权码。
   - 下载 `licenses.json`。
   - 检查授权码存在且未绑定机器码。
   - 写入当前机器码。
   - 上传覆盖 `licenses.json`。
   - 本地缓存授权信息。
5. 后续启动流程：
   - 读取本地缓存授权码。
   - 联网下载 `licenses.json`。
   - 校验授权码存在且机器码匹配。
   - 通过则进入主界面。

### 8.2 推荐后续优化顺序

1. 实现联网激活与校验。
2. 增加本地缓存，避免每次启动都弹窗。
3. 对本地缓存做 RSA 签名，防止篡改。
4. 引入短期离线缓存，允许断网使用一段时间。
5. 后端 API 替代客户端直接写七牛云，提升安全性。

---

## 9. 版本记录

| 版本 | 日期 | 说明 |
|------|------|------|
| 1.0 | 2026-07-27 | 完成本地授权表验证方案及第一阶段实现。 |
| 1.1 | 2026-07-27 | 修复授权表结构：`machineCodes` 数组改为 `machineCode` 字符串，确保一码一机。 |
