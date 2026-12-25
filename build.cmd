@echo off
rem Builds Crossbar.exe with the C# compiler that ships inside Windows.
set FX=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
set REFS=/r:"%FX%\WPF\PresentationCore.dll" /r:"%FX%\WPF\PresentationFramework.dll" /r:"%FX%\WPF\WindowsBase.dll" /r:"%FX%\WPF\UIAutomationProvider.dll" /r:"%FX%\WPF\UIAutomationTypes.dll" /r:"%FX%\System.Xaml.dll" /r:Microsoft.VisualBasic.dll
"%FX%\csc.exe" /nologo /codepage:65001 /optimize /target:winexe /out:"%~dp0Crossbar.exe" /win32icon:"%~dp0icon.ico" /win32manifest:"%~dp0app.manifest" %REFS% "%~dp0App.cs" "%~dp0Editor.cs" "%~dp0Files.cs" "%~dp0Sound.cs"
