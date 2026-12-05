<#
.SYNOPSIS
    TrainCrew CCTV 一键安装脚本。无需 Visual Studio，也无需编译。

.DESCRIPTION
    自动完成以下步骤：
      1. 定位 TRAIN CREW 游戏目录（可自动搜索 Steam 库）
      2. 检查 BepInEx 6 IL2CPP 是否已安装，缺失时可由本地 zip 安装
      3. 把插件复制到 BepInEx\plugins\TrainCrewCCTV\
      4. 检查 .NET 8 Desktop Runtime（仅 WPF 客户端需要）

.PARAMETER GamePath
    游戏根目录。省略时自动搜索 Steam 库。

.PARAMETER BepInExZip
    本地 BepInEx 6 IL2CPP win-x64 压缩包路径。仅在游戏尚未安装 BepInEx 且需要
    本脚本代为安装时使用。

.EXAMPLE
    .\install-all.ps1

.EXAMPLE
    .\install-all.ps1 -GamePath "D:\SteamLibrary\steamapps\common\TRAIN_CREW_Prologue"

.EXAMPLE
    .\install-all.ps1 -BepInExZip ".\BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793.zip"
#>
[CmdletBinding()]
param(
    [string]$GamePath,
    [string]$BepInExZip
)

$ErrorActionPreference = 'Stop'

function Write-Step([string]$text) { Write-Host "`n==> $text" -ForegroundColor Cyan }
function Write-Ok([string]$text)   { Write-Host "    $text" -ForegroundColor Green }
function Write-Warn2([string]$text){ Write-Host "    $text" -ForegroundColor Yellow }
function Write-Err([string]$text)  { Write-Host "    $text" -ForegroundColor Red }

# ---------------------------------------------------------------- 定位游戏目录
function Find-GameDirectory {
    $candidates = New-Object System.Collections.Generic.List[string]

    # 1) Steam 安装路径（注册表）
    $steamRoots = @()
    foreach ($key in @('HKCU:\Software\Valve\Steam', 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam', 'HKLM:\SOFTWARE\Valve\Steam')) {
        try {
            $item = Get-ItemProperty -Path $key -ErrorAction SilentlyContinue
            if ($item) {
                if ($item.SteamPath) { $steamRoots += $item.SteamPath }
                if ($item.InstallPath) { $steamRoots += $item.InstallPath }
            }
        } catch { }
    }

    # 2) 解析每个库的 libraryfolders.vdf，取出所有库路径
    $libraries = New-Object System.Collections.Generic.List[string]
    foreach ($root in $steamRoots) {
        if (-not (Test-Path $root)) { continue }
        if (-not $libraries.Contains($root)) { $libraries.Add($root) }
        $vdf = Join-Path $root 'steamapps\libraryfolders.vdf'
        if (Test-Path $vdf) {
            foreach ($line in Get-Content $vdf) {
                if ($line -match '"path"\s+"([^"]+)"') {
                    $p = $matches[1] -replace '\\\\', '\'
                    if ((Test-Path $p) -and -not $libraries.Contains($p)) { $libraries.Add($p) }
                }
            }
        }
    }

    foreach ($lib in $libraries) {
        $c = Join-Path $lib 'steamapps\common\TRAIN_CREW_Prologue'
        if (Test-Path (Join-Path $c 'TrainCrew.exe')) { $candidates.Add($c) }
    }

    # 3) 兜底：常见位置
    foreach ($drive in (Get-PSDrive -PSProvider FileSystem).Name) {
        foreach ($sub in @('SteamLibrary\steamapps\common', 'Steam\steamapps\common', 'Program Files (x86)\Steam\steamapps\common')) {
            $c = Join-Path "${drive}:\" "$sub\TRAIN_CREW_Prologue"
            if (Test-Path (Join-Path $c 'TrainCrew.exe')) {
                if (-not $candidates.Contains($c)) { $candidates.Add($c) }
            }
        }
    }

    if ($candidates.Count -eq 0) { return $null }
    return $candidates[0]
}

Write-Host @"
==================================================
  TrainCrew CCTV 安装程序
==================================================
"@ -ForegroundColor White

Write-Step '定位游戏目录'

if (-not $GamePath) {
    $GamePath = Find-GameDirectory
    if (-not $GamePath) {
        Write-Err '未能自动找到 TRAIN CREW。'
        Write-Host "请手动指定游戏目录，例如：" -ForegroundColor Gray
        Write-Host '  .\install-all.ps1 -GamePath "D:\SteamLibrary\steamapps\common\TRAIN_CREW_Prologue"' -ForegroundColor Gray
        exit 1
    }
}

if (-not (Test-Path (Join-Path $GamePath 'TrainCrew.exe'))) {
    Write-Err "该目录下没有 TrainCrew.exe：$GamePath"
    exit 1
}
Write-Ok "游戏目录：$GamePath"

# ---------------------------------------------------------------- BepInEx
Write-Step '检查 BepInEx'

$bepInExDir = Join-Path $GamePath 'BepInEx'
$coreDir = Join-Path $bepInExDir 'core'
$hasBepInEx = (Test-Path (Join-Path $coreDir 'BepInEx.Unity.IL2CPP.dll')) -and
              (Test-Path (Join-Path $coreDir 'BepInEx.Core.dll'))

if ($hasBepInEx) {
    Write-Ok 'BepInEx 6 IL2CPP 已安装'
}
else {
    Write-Warn2 '未检测到 BepInEx 6 IL2CPP'

    if ($BepInExZip -and (Test-Path $BepInExZip)) {
        Write-Ok "从本地压缩包安装：$BepInExZip"
        Expand-Archive -Path $BepInExZip -DestinationPath $GamePath -Force
        $hasBepInEx = Test-Path (Join-Path $coreDir 'BepInEx.Unity.IL2CPP.dll')
        if (-not $hasBepInEx) {
            Write-Err '解压后仍未找到 BepInEx\core\BepInEx.Unity.IL2CPP.dll，请确认压缩包适用于 Unity IL2CPP x64。'
            exit 1
        }
        Write-Ok 'BepInEx 安装完成'
    }
    else {
        Write-Host ''
        Write-Host '  需要先安装 BepInEx 6（IL2CPP 版本，不是 BepInEx 5）：' -ForegroundColor White
        Write-Host '    下载：https://builds.bepinex.dev/projects/bepinex_be' -ForegroundColor Gray
        Write-Host '    选择  Build 793  →  Unity.IL2CPP-win-x64  →  下载 zip' -ForegroundColor Gray
        Write-Host ''
        Write-Host '  下载后有两种做法：' -ForegroundColor White
        Write-Host '    A. 把 zip 解压到游戏根目录，重新运行本脚本' -ForegroundColor Gray
        Write-Host '    B. 直接指定 zip 让脚本安装：' -ForegroundColor Gray
        Write-Host '       .\install-all.ps1 -BepInExZip ".\BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793.zip"' -ForegroundColor Gray
        exit 2
    }
}

$interopDir = Join-Path $bepInExDir 'interop'
$needsFirstRun = -not (Test-Path $interopDir)

# ---------------------------------------------------------------- 安装插件
Write-Step '安装 TrainCrew CCTV 插件'

$sourceDir = Join-Path $PSScriptRoot 'BepInEx\plugins\TrainCrewCCTV'
if (-not (Test-Path $sourceDir)) { $sourceDir = $PSScriptRoot }
$required = @('TrainCrewCCTV.Server.Plugin.dll', 'TrainCrewCCTV.Server.Http.dll')
foreach ($name in $required) {
    if (-not (Test-Path (Join-Path $sourceDir $name))) {
        Write-Err "安装包不完整，缺少：$name"
        Write-Err "请确认本脚本与 BepInEx\plugins\TrainCrewCCTV\ 目录处于同一层。"
        exit 1
    }
}

$target = Join-Path $bepInExDir 'plugins\TrainCrewCCTV'
New-Item -ItemType Directory -Path $target -Force | Out-Null
foreach ($name in $required) {
    Copy-Item (Join-Path $sourceDir $name) $target -Force
    Write-Ok $name
}

# ---------------------------------------------------------------- 运行时检查
Write-Step '检查 .NET 运行时'

$net8 = $null
try {
    $net8 = & dotnet --list-runtimes 2>$null | Select-String 'Microsoft.WindowsDesktop.App 8\.'
} catch { }
if ($net8) {
    Write-Ok '.NET 8 Desktop Runtime 已安装（WPF 客户端可用）'
}
else {
    Write-Warn2 '未检测到 .NET 8 Desktop Runtime'
    Write-Warn2 'WPF 客户端需要它：https://dotnet.microsoft.com/download/dotnet/8.0'
    Write-Warn2 '不装也可以使用浏览器观看，或使用 LegacyClient（需 .NET Framework 4.5.2）'
}

# ---------------------------------------------------------------- 完成
Write-Host ''
Write-Host '==================================================' -ForegroundColor Green

if ($needsFirstRun) {
    Write-Host ' 安装完成，还需最后一步：' -ForegroundColor Yellow
    Write-Host ' 启动一次游戏，让 BepInEx 生成 interop 程序集。' -ForegroundColor White
    Write-Host ' 首次启动可能需要 1～3 分钟，看到主菜单即可退出。' -ForegroundColor Gray
    Write-Host ' 之后再次启动游戏，插件就会生效。' -ForegroundColor Gray
}
else {
    Write-Host ' 安装完成！' -ForegroundColor Green
    Write-Host ' 启动游戏后，浏览器打开： http://127.0.0.1:50310/' -ForegroundColor White
}

Write-Host ''
Write-Host " 插件位置：$target" -ForegroundColor Gray
Write-Host ' 副屏访问：把 BepInEx\config\traincrew.cctv.server.cfg 里的' -ForegroundColor Gray
Write-Host '           BindAddress 改成 0.0.0.0，并用管理员放行 50310 端口' -ForegroundColor Gray
Write-Host '==================================================' -ForegroundColor Green
