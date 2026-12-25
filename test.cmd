@echo off
rem Builds and runs the tests.
set FX=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
set REFS=/r:"%FX%\WPF\PresentationCore.dll" /r:"%FX%\WPF\PresentationFramework.dll" /r:"%FX%\WPF\WindowsBase.dll" /r:"%FX%\WPF\UIAutomationProvider.dll" /r:"%FX%\WPF\UIAutomationTypes.dll" /r:"%FX%\System.Xaml.dll" /r:Microsoft.VisualBasic.dll
"%FX%\csc.exe" /nologo /codepage:65001 /optimize  /out:"%TEMP%\CrossbarTests.exe" /main:Tests /win32manifest:"%~dp0app.manifest" %REFS% "%~dp0App.cs" "%~dp0Editor.cs" "%~dp0Files.cs" "%~dp0Sound.cs" "%~dp0Tests.cs" && "%TEMP%\CrossbarTests.exe"
