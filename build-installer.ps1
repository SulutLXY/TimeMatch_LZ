# Build and package script for TimeMatch WPF
# Usage: .\build-installer.ps1 [-Configuration Release] [-Runtime win-x64] [-SkipInstaller]
[CmdletBinding()]
param (
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64",
    [switch]$SkipInstaller,
    [string]$InnoSetupPath = "C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
)

$ErrorActionPreference = "Stop"

$root = $PSScriptRoot
$dotnet = Join-Path $root ".dotnet\dotnet.exe"
$csproj = Join-Path $root "TimeMatch.Wpf\TimeMatch.Wpf.csproj"
$iss = Join-Path $root "TimeMatch_Setup.iss"
$publishDir = Join-Path $root "publish"

function Test-Tool {
    param ([string]$Path, [string]$Name)
    if (-not (Test-Path $Path)) {
        throw "$Name 未找到：$Path"
    }
}

function Get-ProjectVersion {
    param ([string]$ProjectPath)
    [xml]$proj = Get-Content -Path $ProjectPath -Encoding UTF8
    $versionNode = $proj.Project.PropertyGroup.Version | Select-Object -First 1
    if (-not $versionNode) {
        throw "无法从 $ProjectPath 读取 <Version>"
    }
    return $versionNode.ToString().Trim()
}

function Update-IssVersion {
    param ([string]$IssPath, [string]$Version)
    $content = Get-Content -Path $IssPath -Encoding UTF8 -Raw
    $pattern = '#define MyAppVersion "[^"]+"'

    if ($content -notmatch $pattern) {
        Write-Warning "未在 $IssPath 中找到 #define MyAppVersion，请手动检查"
        return
    }

    $newContent = $content -replace $pattern, "#define MyAppVersion `"$Version`""
    Set-Content -Path $IssPath -Value $newContent -Encoding UTF8 -NoNewline
}

function Stop-TimeMatchProcess {
    $processes = Get-Process -Name "TimeMatch" -ErrorAction SilentlyContinue
    if ($processes) {
        Write-Host "检测到运行中的 TimeMatch 进程，正在结束..." -ForegroundColor Yellow
        $processes | Stop-Process -Force
        Start-Sleep -Seconds 2
    }
}

function Clear-PublishDirectory {
    param ([string]$Path)
    if (Test-Path $Path) {
        Write-Host "清理发布目录：$Path" -ForegroundColor Cyan
        Remove-Item -Path $Path -Recurse -Force -ErrorAction Stop
    }
    New-Item -ItemType Directory -Path $Path -Force | Out-Null
}

function Invoke-DotNetPublish {
    param ([string]$ProjectPath, [string]$Configuration, [string]$Runtime, [string]$Output)

    Write-Host "正在发布 $Configuration / $Runtime ..." -ForegroundColor Cyan
    & $dotnet publish $ProjectPath `
        -c $Configuration `
        -o $Output `
        --self-contained true `
        -r $Runtime `
        -p:PublishSingleFile=true `
        --nologo

    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish 失败"
    }
}

function Invoke-InnoSetup {
    param ([string]$IssPath, [string]$InnoSetupExecutable)

    Write-Host "正在构建安装包..." -ForegroundColor Cyan
    & $InnoSetupExecutable $IssPath

    if ($LASTEXITCODE -ne 0) {
        throw "Inno Setup 构建失败"
    }
}

# 验证依赖
Test-Tool -Path $dotnet -Name ".NET SDK"
Test-Tool -Path $csproj -Name "项目文件"
Test-Tool -Path $iss -Name "Inno Setup 脚本"

if (-not $SkipInstaller) {
    Test-Tool -Path $InnoSetupPath -Name "Inno Setup 编译器"
}

# 读取并同步版本
$version = Get-ProjectVersion -ProjectPath $csproj
Write-Host "项目版本：$version" -ForegroundColor Green

Update-IssVersion -IssPath $iss -Version $version

# 结束运行中的进程并清理发布目录
Stop-TimeMatchProcess
Clear-PublishDirectory -Path $publishDir

# 发布项目
Invoke-DotNetPublish -ProjectPath $csproj -Configuration $Configuration -Runtime $Runtime -Output $publishDir

# 构建安装包
if (-not $SkipInstaller) {
    Invoke-InnoSetup -IssPath $iss -InnoSetupExecutable $InnoSetupPath

    $installerDir = Join-Path $root "installer"
    $installerFile = Join-Path $installerDir "TimeMatch_Setup_$version.exe"
    if (Test-Path $installerFile) {
        $message = "安装包已生成：" + $installerFile
        Write-Host $message -ForegroundColor Green
    }
    else {
        Write-Warning "未找到生成的安装包：$installerFile"
    }
}

$doneMessage = "打包完成。"
Write-Host $doneMessage -ForegroundColor Green
exit 0
