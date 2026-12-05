@echo off
chcp 65001 >nul
setlocal

rem TrainCrew CCTV 一键安装（双击运行）
rem 传参示例：install.bat -GamePath "D:\SteamLibrary\steamapps\common\TRAIN_CREW_Prologue"

set "SCRIPT=%~dp0install-all.ps1"
if not exist "%SCRIPT%" (
    echo [错误] 找不到 install-all.ps1
    echo        请确认本文件与 install-all.ps1 在同一目录。
    pause
    exit /b 1
)

rem 优先使用 PowerShell 7（对 UTF-8 处理更可靠），没有则回退到系统自带 PowerShell
where pwsh >nul 2>nul
if %ERRORLEVEL%==0 (
    pwsh -NoProfile -ExecutionPolicy Bypass -File "%SCRIPT%" %*
) else (
    powershell -NoProfile -ExecutionPolicy Bypass -File "%SCRIPT%" %*
)
set "CODE=%ERRORLEVEL%"

echo.
if "%CODE%"=="0" (
    echo 安装完成。
) else (
    echo 安装未完成，退出码 %CODE%。
)
echo.
pause
exit /b %CODE%
