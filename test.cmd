@echo off
setlocal
cd /d "%~dp0"
call build.cmd
if errorlevel 1 exit /b 1
set "fx=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
set "wpf=%fx%\WPF"
"%fx%\csc.exe" /nologo /platform:x64 /codepage:65001 /out:Tests.exe /reference:powershellGUI.exe /reference:"%wpf%\PresentationCore.dll" /reference:"%wpf%\PresentationFramework.dll" /reference:"%wpf%\WindowsBase.dll" /reference:System.Xaml.dll Tests.cs
if errorlevel 1 exit /b 1
if "%~1"=="--updates" goto updates
if "%~1"=="--live-updates" goto updates
Tests.exe
if errorlevel 1 exit /b 1
"%windir%\System32\WindowsPowerShell\v1.0\powershell.exe" -NonInteractive -NoProfile -File Verify.ps1
if errorlevel 1 exit /b 1
"%windir%\System32\WindowsPowerShell\v1.0\powershell.exe" -NonInteractive -NoProfile -File Simulate.ps1
if errorlevel 1 exit /b 1
set "core=%ProgramW6432%\PowerShell\7\pwsh.exe"
if not exist "%core%" exit /b 0
"%core%" -NonInteractive -NoProfile -File Verify.ps1
if errorlevel 1 exit /b 1
"%core%" -NonInteractive -NoProfile -File Simulate.ps1
exit /b %errorlevel%
:updates
Tests.exe %1
exit /b %errorlevel%
