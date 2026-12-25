@echo off
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /main:Tests /out:"%TEMP%\RetroNotepadTests.exe" /win32manifest:"%~dp0app.manifest" /r:System.Windows.Forms.dll /r:System.Drawing.dll "%~dp0RetroNotepad.cs" "%~dp0Tests.cs" && "%TEMP%\RetroNotepadTests.exe"
