# Build and package script: terminate TimeMatch process, publish, and create installer
$ErrorActionPreference = "Stop"

$dotnetPath = Join-Path $PSScriptRoot ".dotnet\dotnet.exe"
$issPath = Join-Path $PSScriptRoot "TimeMatch_Setup.iss"
$csprojPath = Join-Path $PSScriptRoot "TimeMatch.Wpf\TimeMatch.Wpf.csproj"

# Stop running TimeMatch processes to avoid file lock during publish
$processes = Get-Process -Name "TimeMatch" -ErrorAction SilentlyContinue
if ($processes) {
    Write-Host "Stopping TimeMatch processes..."
    $processes | Stop-Process -Force
    Start-Sleep -Seconds 2
}

# Publish the project
& $dotnetPath publish $csprojPath -c Release -o "publish/" --self-contained true -r win-x64 -p:PublishSingleFile=true

# Build installer
& "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" $issPath

Write-Host "Build and package completed."
