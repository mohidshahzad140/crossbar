@echo off
rem Builds RetroNotepad.exe with the C# compiler that ships inside Windows.
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /optimize /target:winexe /out:"%~dp0RetroNotepad.exe" /win32icon:"%~dp0icon.ico" /win32manifest:"%~dp0app.manifest" /r:System.Windows.Forms.dll /r:System.Drawing.dll "%~dp0RetroNotepad.cs"
