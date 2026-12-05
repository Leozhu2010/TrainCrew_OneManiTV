<#
.SYNOPSIS
    构建 TrainCrew CCTV 的发布包。

.DESCRIPTION
    以 Release 配置构建三个项目，并把可分发文件整理到 dist/ 目录，
    同时生成 zip 压缩包。

.PARAMETER GamePath
    TRAIN CREW 游戏根目录，需包含 BepInEx\interop 与 BepInEx\core。
    插件编译需要引用这些程序集。

.PARAMETER Version
    发布包版本号，用于命名 zip。

.EXAMPLE
    .\scripts\build-release.ps1 -GamePath "D:\SteamLibrary\steamapps\common\TRAIN_CREW_Prologue"
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$GamePath,

    [string]$Version = "0.1.0",
    [string]$Configuration = "Release"
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$bepInExDir = Join-Path $GamePath 'BepInEx'
$interopDir = Join-Path $bepInExDir 'interop'

if (-not (Test-Path (Join-Path $bepInExDir 'core'))) {
    throw "找不到 BepInEx\core。请确认已安装 BepInEx 6 IL2CPP：$bepInExDir"
}
if (-not (Test-Path $interopDir)) {
    throw "找不到 BepInEx\interop。请先启动一次游戏以生成代理程序集。"
}

$dist = Join-Path $repoRoot 'dist'
$pluginOut = Join-Path $dist 'BepInEx\plugins\TrainCrewCCTV'
$clientOut = Join-Path $dist 'Client'
$legacyOut = Join-Path $dist 'LegacyClient'

foreach ($p in @($dist, $pluginOut, $clientOut, $legacyOut)) {
    if (Test-Path $p) { Remove-Item $p -Recurse -Force }
    New-Item -ItemType Directory -Path $p -Force | Out-Null
}

Write-Host "==> 构建解决方案 ($Configuration)" -ForegroundColor Cyan
& dotnet build (Join-Path $repoRoot 'TrainCrewCCTV.sln') -c $Configuration `
    -p:EnableWindowsTargeting=true `
    -p:BepInExDir=$bepInExDir `
    -p:InteropDir=$interopDir `
    -p:UseSharedCompilation=false `
    --verbosity minimal
if ($LASTEXITCODE -ne 0) { throw "构建失败 (exit $LASTEXITCODE)" }

Write-Host "==> 收集插件" -ForegroundColor Cyan
$pluginBin = Join-Path $repoRoot "TrainCrewCCTV.Server\Plugin\bin\$Configuration\net6.0"
foreach ($name in @('TrainCrewCCTV.Server.Plugin.dll', 'TrainCrewCCTV.Server.Http.dll')) {
    $src = Join-Path $pluginBin $name
    if (-not (Test-Path $src)) { throw "缺少构建产物：$src" }
    Copy-Item $src $pluginOut -Force
}

Write-Host "==> 收集 WPF 客户端" -ForegroundColor Cyan
$clientBin = Join-Path $repoRoot "TrainCrewCCTV.Client\bin\$Configuration\net8.0-windows\win-x64"
Copy-Item (Join-Path $clientBin '*') $clientOut -Recurse -Force
Remove-Item (Join-Path $clientOut '*.pdb') -Force -ErrorAction SilentlyContinue

Write-Host "==> 收集兼容客户端" -ForegroundColor Cyan
$legacyBin = Join-Path $repoRoot "TrainCrewCCTV.LegacyClient\bin\$Configuration\net452"
Copy-Item (Join-Path $legacyBin 'TrainCrewCCTV.LegacyClient.exe') $legacyOut -Force
Copy-Item (Join-Path $legacyBin 'TrainCrewCCTV.LegacyClient.exe.config') $legacyOut -Force -ErrorAction SilentlyContinue

Write-Host "==> 复制文档与脚本" -ForegroundColor Cyan
Copy-Item (Join-Path $repoRoot 'README.md') $dist -Force
Copy-Item (Join-Path $repoRoot 'LICENSE') $dist -Force -ErrorAction SilentlyContinue
Copy-Item (Join-Path $repoRoot 'scripts\install-all.ps1') $dist -Force
Copy-Item (Join-Path $repoRoot 'scripts\install.bat') $dist -Force

# Windows PowerShell 5.1 会把无 BOM 的 UTF-8 脚本按本地代码页读取，
# 中文注释与字符串会变成乱码并引发语法错误。分发前统一补上 UTF-8 BOM。
$utf8Bom = New-Object System.Text.UTF8Encoding($true)
foreach ($file in @('install-all.ps1')) {
    $path = Join-Path $dist $file
    $text = [System.IO.File]::ReadAllText($path, [System.Text.Encoding]::UTF8)
    [System.IO.File]::WriteAllText($path, $text, $utf8Bom)
}
Write-Host "    已为分发脚本写入 UTF-8 BOM" -ForegroundColor DarkGray

$readme = @"
TrainCrew CCTV $Version
=================================

【怎么装】

  最简单：双击 install.bat

  它做的事：
    - 自动查找 TRAIN CREW 游戏目录
    - 检查 BepInEx 6 IL2CPP 是否已安装
    - 把插件复制到 BepInEx\plugins\TrainCrewCCTV\
    - 检查 .NET 8 运行时

  不需要 Visual Studio，也不需要编译。插件已经是编译好的 DLL。

【如果还没装 BepInEx】

  1. 打开 https://builds.bepinex.dev/projects/bepinex_be
  2. 下载 Build 793 的 Unity.IL2CPP-win-x64 压缩包
  3. 把 zip 放到本目录，然后运行：
       install.bat -BepInExZip ".\BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793.zip"
     或直接解压到游戏根目录后再双击 install.bat

【装完之后】

  启动一次游戏，等待 BepInEx 生成 interop（首次 1-3 分钟），
  看到主菜单后退出，再启动游戏即可。

  浏览器打开： http://127.0.0.1:50310/

【目录说明】

  BepInEx\plugins\TrainCrewCCTV\   插件本体
  Client\                          WPF 客户端（需要 .NET 8 Desktop Runtime）
  LegacyClient\                    WinForms 兼容客户端（.NET Framework 4.5.2，Vista 可用）

详细说明见 README.md
"@
$readme | Set-Content (Join-Path $dist 'INSTALL.txt') -Encoding UTF8

Write-Host "==> 打包 zip" -ForegroundColor Cyan
$zip = Join-Path $repoRoot "TrainCrewCCTV-$Version.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $dist '*') -DestinationPath $zip -Force

Write-Host ""
Write-Host "完成：" -ForegroundColor Green
Write-Host "  目录 $dist"
Write-Host "  压缩包 $zip"
