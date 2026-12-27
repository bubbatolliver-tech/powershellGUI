@echo off
setlocal
cd /d "%~dp0"
set "fx=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
set "wpf=%fx%\WPF"
"%fx%\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /out:powershellGUI.exe /win32icon:PowerShell.ico /resource:PowerShell.ico,PowerShell.ico /win32manifest:app.manifest /resource:Main.xaml,Main.xaml /reference:"%wpf%\PresentationCore.dll" /reference:"%wpf%\PresentationFramework.dll" /reference:"%wpf%\WindowsBase.dll" /reference:System.Xaml.dll /reference:System.Xml.Linq.dll /reference:System.DirectoryServices.Protocols.dll /reference:System.Net.Http.dll /reference:System.Runtime.Serialization.dll Updates.cs AssistChecks.cs Assistance.cs UserLookup.cs Sessions.cs Reachability.cs DirectoryView.cs ShellEngine.cs powershellGUI.cs Commands.cs Admin.cs ConsoleTools.cs Assistant.cs
exit /b %errorlevel%
