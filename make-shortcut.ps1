# Puts Crossbar on the desktop. Ctrl+Alt+N then opens it from anywhere, with nothing running in the background.
$s = (New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path ([Environment]::GetFolderPath('Desktop')) 'Crossbar.lnk'))
$s.TargetPath = Join-Path $PSScriptRoot 'Crossbar.exe'
$s.WorkingDirectory = $PSScriptRoot
$s.Hotkey = 'Ctrl+Alt+N'
$s.Description = 'Big lists and notes'
$s.Save()
$s.FullName
