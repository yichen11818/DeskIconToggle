<#
.SYNOPSIS
    把 DeskIconToggle 安装到本机（当前用户），并设为开机自启。

.DESCRIPTION
    - 安装目录：%LOCALAPPDATA%\Programs\DeskIconToggle
    - 创建开始菜单快捷方式，可选创建桌面快捷方式
    - 默认写入 HKCU\...\Run 实现开机自启
    - 安装完成后立即启动

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\install.ps1

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\install.ps1 -DesktopShortcut -NoAutoStart
#>
[CmdletBinding()]
param(
    [switch]$DesktopShortcut,
    [switch]$NoAutoStart,
    [string]$SourceExe
)

$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
if (-not $root) { $root = Split-Path -Parent $MyInvocation.MyCommand.Definition }
if (-not $SourceExe) { $SourceExe = Join-Path $root 'DeskIconToggle.exe' }

$installDir = Join-Path $env:LOCALAPPDATA 'Programs\DeskIconToggle'
$targetExe  = Join-Path $installDir 'DeskIconToggle.exe'

# 1) 源文件检查 / 必要时现场编译
if (-not (Test-Path $SourceExe)) {
    Write-Host "未找到已编译的 exe，尝试现场编译..." -ForegroundColor Yellow
    & (Join-Path $root 'build.ps1') -Output $SourceExe
}
if (-not (Test-Path $SourceExe)) { throw "找不到 $SourceExe" }

# 2) 停掉正在运行的实例，避免文件占用
Get-Process DeskIconToggle -ErrorAction SilentlyContinue | ForEach-Object {
    Write-Host "停止运行中的实例 PID=$($_.Id)"
    $_ | Stop-Process -Force
}
Start-Sleep -Milliseconds 500

# 3) 复制到安装目录
New-Item -ItemType Directory -Path $installDir -Force | Out-Null
Copy-Item $SourceExe $targetExe -Force
Write-Host "已安装到 : $targetExe" -ForegroundColor Green

# 4) 快捷方式
$ws = New-Object -ComObject WScript.Shell

$startMenu = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs'
$lnkStart = Join-Path $startMenu '桌面图标显隐.lnk'
$s = $ws.CreateShortcut($lnkStart)
$s.TargetPath       = $targetExe
$s.WorkingDirectory = $installDir
$s.Description      = '桌面图标一键显隐（中键点桌面显示图标）'
$s.IconLocation     = "$targetExe,0"
$s.Save()
Write-Host "开始菜单 : $lnkStart"

if ($DesktopShortcut) {
    $lnkDesk = Join-Path ([Environment]::GetFolderPath('Desktop')) '桌面图标显隐.lnk'
    $s2 = $ws.CreateShortcut($lnkDesk)
    $s2.TargetPath       = $targetExe
    $s2.WorkingDirectory = $installDir
    $s2.Description      = '桌面图标一键显隐（中键点桌面显示图标）'
    $s2.IconLocation     = "$targetExe,0"
    $s2.Save()
    Write-Host "桌面快捷 : $lnkDesk"
}

# 5) 开机自启
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
if ($NoAutoStart) {
    Remove-ItemProperty -Path $runKey -Name 'DeskIconToggle' -ErrorAction SilentlyContinue
    Write-Host "开机自启 : 已关闭"
} else {
    Set-ItemProperty -Path $runKey -Name 'DeskIconToggle' -Value "`"$targetExe`""
    Write-Host "开机自启 : 已开启"
}

# 6) 启动
Start-Process -FilePath $targetExe
Start-Sleep -Milliseconds 1500

$p = Get-Process DeskIconToggle -ErrorAction SilentlyContinue
if ($p) {
    Write-Host ("已启动   : PID={0}  内存={1:N1}MB" -f $p.Id, ($p.WorkingSet64 / 1MB)) -ForegroundColor Green
    Write-Host ""
    Write-Host "用法：鼠标中键点一下桌面空白 -> 显示图标；再点一下 -> 收起（或 8 秒自动收起）。"
    Write-Host "配置：右键任务栏托盘里的圆点图标。"
} else {
    throw "启动失败"
}
