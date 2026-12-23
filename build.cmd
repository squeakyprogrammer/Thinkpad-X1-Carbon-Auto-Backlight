@echo off
rem Builds AutoBacklight.exe with the compiler that ships with Windows, then runs its self-check.
cd /d "%~dp0"
set NET=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
set META=%WINDIR%\System32\WinMetadata
"%NET%\csc.exe" /nologo /target:winexe /platform:x64 /out:AutoBacklight.exe /resource:Window.xaml,Window.xaml ^
 /r:"%NET%\WPF\PresentationFramework.dll" /r:"%NET%\WPF\PresentationCore.dll" /r:"%NET%\WPF\WindowsBase.dll" /r:"%NET%\System.Xaml.dll" ^
 /r:"%NET%\WPF\UIAutomationTypes.dll" /r:"%NET%\WPF\UIAutomationProvider.dll" ^
 /r:"%NET%\System.Runtime.dll" /r:"%NET%\System.Runtime.InteropServices.WindowsRuntime.dll" ^
 /r:"%META%\Windows.Devices.winmd" /r:"%META%\Windows.Foundation.winmd" AutoBacklight.cs || exit /b 1
start /wait "" AutoBacklight.exe /test || (echo Self-check failed & exit /b 1)
echo Built AutoBacklight.exe
