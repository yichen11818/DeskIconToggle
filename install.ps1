<#
.SYNOPSIS
    把 DeskIconToggle 安装到本机（当前用户），并设为开机自启。

.DESCRIPTION
    - 安装目录：%LOCALAPPDATA%\Programs\DeskIconToggle
    - 开始菜单建一组快捷方式：启动 / 退出 / 恢复显示桌面图标
    - 默认写入 HKCU\...\Run 实现开机自启
    - 安装完成后立即启动

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\install.ps1

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\install.ps1 -NoAutoStart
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

# 2) 停掉正在运行的实例
Get-Process DeskIconToggle -ErrorAction SilentlyContinue | ForEach-Object {
    Write-Host "停止运行中的实例 PID=$($_.Id)"
    $_ | Stop-Process -Force
}
Start-Sleep -Milliseconds 600

# 3) 复制到安装目录
New-Item -ItemType Directory -Path $installDir -Force | Out-Null
Copy-Item $SourceExe $targetExe -Force
Write-Host "已安装到 : $targetExe" -ForegroundColor Green

# 4) 开始菜单快捷方式（放在同一个文件夹里）
$ws = New-Object -ComObject WScript.Shell
$menuDir = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\桌面图标显隐'
New-Item -ItemType Directory -Path $menuDir -Force | Out-Null

function New-Lnk {
    param($Path, $ArgLine, $Desc)
    $s = $ws.CreateShortcut($Path)
    $s.TargetPath       = $targetExe
    $s.Arguments        = $ArgLine
    $s.WorkingDirectory = $installDir
    $s.Description      = $Desc
    $s.IconLocation     = "$targetExe,0"
    $s.Save()
}

New-Lnk (Join-Path $menuDir '启动桌面图标显隐.lnk')  ''      '启动桌面图标显隐'
New-Lnk (Join-Path $menuDir '退出桌面图标显隐.lnk')  'exit'  '退出桌面图标显隐并恢复图标'
New-Lnk (Join-Path $menuDir '恢复显示桌面图标.lnk')  'show'  '不管程序状态，直接恢复显示桌面图标'
Write-Host "开始菜单 : $menuDir"

if ($DesktopShortcut) {
    $lnkDesk = Join-Path ([Environment]::GetFolderPath('Desktop')) '桌面图标显隐.lnk'
    New-Lnk $lnkDesk '' '桌面图标显隐'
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
} else {
    throw "启动失败"
}

Write-Host ""
Write-Host "================ 怎么用 ================" -ForegroundColor Cyan
Write-Host "  显示图标 : 鼠标【中键】点一下桌面空白处"
Write-Host "  收起图标 : 再点一下，或等 8 秒自动收起"
Write-Host "  快速切换 : 全局热键 Ctrl+Alt+D（任何地方都行）"
Write-Host ""
Write-Host "================ 怎么退出 ==============" -ForegroundColor Cyan
Write-Host "  方式一 : 开始菜单 -> 桌面图标显隐 -> 退出桌面图标显隐"
Write-Host "  方式二 : 任务栏 ^ 折叠区里右键圆点图标 -> 退出"
Write-Host "  方式三 : 命令行 DeskIconToggle.exe exit"
Write-Host ""
Write-Host "  如果托盘图标看不见：设置 -> 个性化 -> 任务栏 -> 其他系统托盘图标"
Write-Host "  -> 把「桌面图标显隐」打开，图标就会常驻在任务栏上。"
Write-Host ""
