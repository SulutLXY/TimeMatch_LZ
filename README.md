# TimeMatch

TimeMatch 是一款面向影视特效与短视频制作流程的 Windows 桌面工具，用于批量核对视频时长、对分镜修改需求进行分类与难度分级，并提供视频转码、加水印、按表格统一时长等输出处理能力。

---

## 目录

- [功能概述](#功能概述)
- [系统要求](#系统要求)
- [安装与授权](#安装与授权)
- [快速上手](#快速上手)
  - [Tab 1：时长核对与分类](#tab-1时长核对与分类)
  - [Tab 2：视频输出处理](#tab-2视频输出处理)
- [配置说明](#配置说明)
  - [授权验证配置](#授权验证配置)
  - [API 配置](#api-配置)
  - [分类库（L1 / L2）](#分类库l1--l2)
- [项目结构](#项目结构)
- [构建与打包](#构建与打包)
- [注意事项](#注意事项)

---

## 功能概述

| 模块 | 说明 |
|------|------|
| **时长核对与分类** | 读取分镜表（Excel / CSV），扫描本地视频，校验实际时长与表格时长是否一致，对修改需求进行 L1/L2/L3 分类和 L1-L5 难度分级，输出汇总 Excel。 |
| **视频输出处理** | 支持视频加水印、常见格式转 MP4 压缩、按 Excel 批量统一视频时长。 |
| **分类库管理** | 可配置 L1 关键词强制规则与 L2 AI 参考分类，支持自定义扩展。 |
| **授权验证（本地模式）** | 启动时根据 `Assets/SettingCheck.json` 中的机器码白名单进行本地授权校验，未授权需输入授权码激活。 |

---

## 系统要求

- Windows 10 / Windows 11（64 位）
- 已安装 [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)（运行安装版时通常已自带，因为安装包为自包含发布）
- 如需本地开发 / 构建，需要 .NET 8 SDK
- 视频处理功能依赖内置的 `ffmpeg.exe` 与 `ffprobe.exe`

---

## 安装与授权

1. 下载安装包 `TimeMatch_Setup_<版本号>.exe`（位于 `installer/`）。
2. 双击运行，按向导完成安装。
3. 安装完成后，桌面或开始菜单会生成 `TimeMatch` 快捷方式。

> 安装包采用自包含（self-contained）单文件发布，无需额外安装 .NET 运行时。

### 首次启动授权

程序启动时会先检查授权：

1. 读取安装目录下 `Assets/SettingCheck.json` 中的授权配置。
2. 获取本机硬盘序列号作为机器码，并与配置中的白名单比对。
3. 若机器码在白名单中，自动进入主界面。
4. 若不在白名单，弹出授权窗口，要求输入授权码。输入正确且配置允许后即可进入主界面。

当前实现为**本地授权模式**，联网激活与七牛云同步为后续扩展功能。

---

## 快速上手

启动程序后，主界面分为两个 Tab。

### Tab 1：时长核对与分类

#### 工作模式

| 模式 | 输入 | 用途 |
|------|------|------|
| **仅视频统计** | 源文件夹 | 只扫描视频，输出时长、分辨率、路径等信息，难度统一为 L5。 |
| **仅表格分类** | 分镜表 | 只读取分镜表，对修改要求进行规则 / AI 分类与难度分级。 |
| **视频 + 表格对照** | 源文件夹 + 分镜表 | 视频与表格按文件名匹配，输出“表中已有 / 新增 / 视频缺失”三类结果，并做分类和难度分级。 |

#### 操作步骤

1. 选择**源文件夹**（可拖拽或点击浏览）。
2. 选择**分镜表**（`.xlsx` / `.xls` / `.csv`）。
3. （可选）点击 **L2 分类库 → 打开配置库**，维护分类规则。
4. 选择**输出文件夹**，留空则默认使用源文件夹或分镜表所在目录。
5. 填写 **API Key**（仅在使用 AI 分类/难度分级时需要；留空则仅使用程序规则）。
6. 选择**工作模式**，点击**开始处理**。
7. 处理完成后，右侧会显示结果列表，并自动生成带时间戳的 Excel：`TimeMatch_YYYYMMDD_HHMMSS.xlsx`。

#### 输出 Excel 字段说明

- **文件名 / 相对路径**：视频文件名与相对路径。
- **需求分类**：AI / 规则分类结果。
- **难度等级**：L1 / L2 / L3 / L4 / L5。
- **层级**：L1（程序强制规则）、L2（配置库分类）、L3（AI 自创分类）、OTHER（其他）。
- **修改要求**：从分镜表合并的需求文本。
- **原始时长**：视频实际时长。
- **修正时长**：≤4 秒的视频自动修正为 4 秒，用于后续报价/排期统计。
- **时长校验**：实际时长与表格时长是否一致。
- **低于 2 秒 / 低于 4 秒**：短时长标记。
- **分辨率**：视频宽高。
- **读取状态 / 来源**：视频读取结果，以及“表中已有 / 新增 / 视频缺失”。

---

### Tab 2：视频输出处理

#### 工作模式

| 模式 | 说明 |
|------|------|
| **视频水印** | 为视频添加图片水印，支持居中、右下角、左上角、全屏平铺、随机漂移；可嵌入用户 ID 与时间戳。 |
| **常见视频转 MP4 压缩** | 支持 MOV / MP4 / AVI / MKV / WMV 等常见格式，统一输出为 1080P / 30fps / 3000kbps CBR MP4；低于 4 秒的视频自动慢放至 4 秒。 |
| **表格批量处理** | 读取 Excel 中的“文件名 + 目标时长”，按文件名匹配后统一变速输出为指定时长。 |

#### 操作步骤

1. 选择**源文件夹**。
2. 选择**输出文件夹**。
3. 选择**工作模式**并配置对应参数。
4. （水印模式）选择水印图片，设置位置、透明度、缩放、是否嵌入用户信息。
5. （表格模式）选择包含“文件名”和“原始时长/目标时长”列的 Excel。
6. 在右侧列表勾选需要处理的文件，点击**开始处理**。

---

## 配置说明

### 授权验证配置

授权配置独立存放在 `TimeMatch.Wpf/Assets/license-config.json`，发布后会复制到安装目录 `Assets/` 下。该文件完全与工具通用配置解耦，可手动增删授权条目，适合小范围内部使用。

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

- `defaultLicenseCode`：授权窗口默认填充的授权码（仅提示，不会自动通过验证）。
- `licenses`：授权码列表，**一个授权码只能绑定一台机器**。
  - `code`：授权码。
  - `machineCode`：已绑定的机器码。

#### 如何获取机器码

在本机运行以下 PowerShell 命令：

```powershell
Get-WmiObject -Class Win32_DiskDrive | Select-Object -First 1 Model, SerialNumber
```

将 `SerialNumber` 中的非字母数字字符去掉后填入 `machineCodes`。例如序列号为 `3833_3231_3039_3136_50C6_8E09_3235_3233`，标准化后为 `383332313039313650C68E0932353233`。

#### 新增同事授权

1. 让同事运行上面的 PowerShell 命令，把机器码发给你。
2. 在 `license-config.json` 中新增一个 `LicenseEntry`，或在现有条目中追加机器码。
3. 重新打包发布即可。

示例：

```json
{
  "defaultLicenseCode": "A1B2-C3D4-E5F6",
  "licenses": [
    {
      "code": "A1B2-C3D4-E5F6",
      "machineCode": "383332313039313650C68E0932353233"
    },
    {
      "code": "P0K2-C3F9-E5A8",
      "machineCode": "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
    }
  ]
}
```

---

### API 配置

- 支持 **DeepSeek** 与 **云雾（Yunwu）** 两个平台。
- 默认模型为 `deepseek-v4-flash`。
- API Key 仅用于 AI 分类与难度分级；留空时程序仍会通过 L1 规则与二次筛选完成基础分类。

### 分类库（L1 / L2）

配置存储在 `%AppData%\TimeMatch\category-library.json`，可通过界面维护。

- **L1 规则**：程序强制关键词匹配，优先级最高。命中后不再调用 AI。
- **L2 类型**：AI 分类时的参考库。若需求语义符合，即使表述不同也会归入该分类。
- **L3 分类**：当需求既无法命中 L1，也无法命中 L2 时，由 AI 自创的分类。出现次数少于 4 次的 L3 分类会被低频归并到“其他”。

默认内置 L1 规则：`系统提示`、`威亚`。
默认内置 L2 类型：`背景修改`、`光流变人`、`能量汇集`、`光入场`、`气流缠绕`。

---

## 项目结构

```text
TimeMatch.Wpf/
├── App.xaml / App.xaml.cs          # 应用入口与启动流程（含授权校验）
├── MainWindow.xaml / .cs           # 主窗口
├── LicenseWindow.xaml / .cs        # 授权验证窗口
├── VideoOutputView.xaml / .cs      # 视频输出处理 Tab
├── ConfigLibraryWindow.xaml / .cs    # L1/L2 分类库配置窗口
├── Converters/                     # XAML 值转换器
├── Models/                         # 数据模型
├── Services/                       # 业务逻辑服务
├── ViewModels/                     # MVVM 视图模型
├── Assets/                         # 图标、水印图、授权配置等
└── tools/                          # ffmpeg.exe / ffprobe.exe
```

### 核心服务

| 文件 | 职责 |
|------|------|
| `Matcher.cs` | 视频与表格匹配、时长修正、来源标记 |
| `TableReader.cs` | 读取 Excel / CSV 分镜表，列名别名映射 |
| `Classifier.cs` | L1 规则 → 二次筛选 → AI 分类 → 同义词/低频归并 |
| `DifficultyClassifier.cs` | 调用 AI 或 fallback 完成 L1-L5 难度分级 |
| `DeepSeekClient.cs` | 封装 DeepSeek / 兼容 OpenAI 接口的批量分类请求 |
| `RuleEngine.cs` | L1 关键词匹配 |
| `NgramFilter.cs` | 基于 4-gram 频次的需求相关性预筛选 |
| `OutputWriter.cs` | 输出汇总 Excel，含颜色标记与统计 |
| `VideoScanner.cs` | 递归扫描视频文件 |
| `VideoInfoService.cs` | 调用 ffprobe 读取视频时长与分辨率 |
| `FfmpegService.cs` | 调用 ffmpeg 完成转码、加水印、时长统一 |
| `ExcelService.cs` | 读取视频输出处理用的 Excel 时长表 |
| `ConfigManager.cs` | 设置持久化 |
| `CategoryLibraryManager.cs` | 分类库持久化与默认库初始化 |
| `LicenseService.cs` | 授权验证核心逻辑（本地模式） |
| `MachineCodeService.cs` | 读取硬盘序列号并标准化为机器码 |
| `LicenseViewModel.cs` | 授权窗口视图模型 |

---

## 构建与打包

### 环境要求

- .NET 8 SDK
- Inno Setup 6（用于生成安装包，默认路径 `C:\Program Files (x86)\Inno Setup 6\ISCC.exe`）

### 命令

```powershell
# 构建并生成安装包
powershell -ExecutionPolicy Bypass -File build-installer.ps1

# 仅发布，不打包
powershell -ExecutionPolicy Bypass -File build-installer.ps1 -SkipInstaller
```

脚本流程：

1. 读取 `TimeMatch.Wpf.csproj` 中的版本号并同步到 `TimeMatch_Setup.iss`。
2. 清理 `publish/` 目录。
3. 执行 `dotnet publish`，生成自包含单文件程序到 `publish/`。
4. 调用 Inno Setup 编译安装包，输出到 `installer/TimeMatch_Setup_<版本>.exe`。

---

## 注意事项

1. **时长取整规则**：小数部分 ≥ 0.7 向上进一，否则舍去；例如 3.7 秒记为 4 秒，3.6 秒记为 3 秒。
2. **短时长处理**：原始时长 ≤ 4 秒时，修正时长强制为 4 秒，便于后续报价/排期统一口径。
3. **文件名匹配**：视频与表格按“去掉扩展名的文件名”进行不区分大小写的匹配。
4. **输出文件**：每次处理会生成新的带时间戳的 Excel，不会覆盖旧文件。
5. **ffmpeg 路径**：优先使用程序目录下 `tools\ffmpeg.exe` 与 `tools\ffprobe.exe`，找不到时会尝试在系统 PATH 中查找。
6. **API 调用失败**：AI 分类或难度分级失败时会自动降级，使用规则结果或 L5 兜底。
7. **授权配置修改**：修改 `Assets/SettingCheck.json` 后需要重新发布或打包，安装目录下的该文件才会更新。
8. **机器码变化**：更换硬盘会导致机器码变化，需要更新 `allowedMachineCodes` 后重新打包或替换安装目录下的配置文件。
