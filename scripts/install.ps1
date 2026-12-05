<#
.SYNOPSIS
    把 TrainCrew CCTV 插件安装到 TRAIN CREW 游戏目录。

.DESCRIPTION
    将插件 DLL 复制到 <游戏>\BepInEx\plugins\TrainCrewCCTV\。
    不修改游戏本体，也不覆盖 BepInEx 自身文件。

.PARAMETER GamePath
    TRAIN CREW 游戏根目录（与 TrainCrew.exe 同级）。

.PARAMETER SourceDir
    插件 DLL 所在目录。默认为脚本同级的 BepInEx\plugins\TrainCrewCCTV。

.EXAMPLE
    .\install.ps1 -GamePath "D:\SteamLibrary\steamapps\common\TRAIN_CREW_Prologue"
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$GamePath,

    [string]$SourceDir
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path (Join-Path $GamePath 'TrainCrew.exe'))) {
    throw "在 $GamePath 下找不到 TrainCrew.exe，请确认游戏路径。"
}

$bepInExDir = Join-Path $GamePath 'BepInEx'
if (-not (Test-Path $bepInExDir)) {
    throw "找不到 BepInEx 目录。请先安装 BepInEx 6 IL2CPP x64 并启动游戏一次。"
}
if (-not (Test-Path (Join-Path $bepInExDir 'interop'))) {
    Write-Warning "尚未发现 BepInEx\interop。请先启动游戏一次以生成代理程序集，否则插件无法加载。"
}

if (-not $SourceDir) {
    $SourceDir = Join-Path $PSScriptRoot 'BepInEx\plugins\TrainCrewCCTV'
    if (-not (Test-Path $SourceDir)) {
        # 从仓库结构直接运行时，回退到已构建的输出目录
        $SourceDir = Join-Path (Split-Path -Parent $PSScriptRoot) 'TrainCrewCCTV.Server\Plugin\bin\Release\net6.0'
    }
}
if (-not (Test-Path $SourceDir)) {
    throw "找不到插件源目录：$SourceDir。请先运行 build-release.ps1。"
}

$target = Join-Path $bepInExDir 'plugins\TrainCrewCCTV'
New-Item -ItemType Directory -Path $target -Force | Out-Null

$required = @('TrainCrewCCTV.Server.Plugin.dll', 'TrainCrewCCTV.Server.Http.dll')
foreach ($name in $required) {
    $src = Join-Path $SourceDir $name
    if (-not (Test-Path $src)) { throw "缺少文件：$src" }
    Copy-Item $src $target -Force
    Write-Host "  已安装 $name"
}

Write-Host ""
Write-Host "安装完成：$target" -ForegroundColor Green
Write-Host "启动游戏后访问 http://127.0.0.1:50310/"
Write-Host "如需副屏访问，请在 BepInEx\config\traincrew.cctv.server.cfg 中把 BindAddress 设为 0.0.0.0"
