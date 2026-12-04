<#
.SYNOPSIS
    编译 DeskIconToggle.exe

.DESCRIPTION
    用 Windows 自带的 .NET Framework 4.x 编译器直接编译，不需要 Visual Studio / .NET SDK。

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\build.ps1
#>
[CmdletBinding()]
param(
    [string]$Output
)

$ErrorActionPreference = 'Stop'

# $PSScriptRoot 在 param 默认值里可能为空，这里再兜一次
$root = $PSScriptRoot
if (-not $root) { $root = Split-Path -Parent $MyInvocation.MyCommand.Definition }
if (-not $Output) { $Output = Join-Path $root 'DeskIconToggle.exe' }

$cscCandidates = @(
    "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe",
    "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe"
)
$csc = $cscCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $csc) { throw "找不到 C# 编译器 csc.exe，请确认已安装 .NET Framework 4.x" }

$src = Join-Path $root 'Program.cs'
if (-not (Test-Path $src)) { throw "找不到源码：$src" }

Write-Host "编译器 : $csc"
Write-Host "源码   : $src"
Write-Host "输出   : $Output"

& $csc /nologo /target:winexe /platform:anycpu /optimize+ /warn:0 `
    /out:"$Output" `
    /r:System.dll /r:System.Core.dll `
    "$src"

if ($LASTEXITCODE -ne 0) { throw "编译失败，exit=$LASTEXITCODE" }

$f = Get-Item $Output
Write-Host ("编译完成：{0}  ({1:N0} 字节)" -f $f.Name, $f.Length) -ForegroundColor Green
