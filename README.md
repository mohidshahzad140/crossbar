# Crossbar

A Windows notepad for big lists and notes, inspired by the PSP and PS3 home menus.

![Crossbar showing a list called Tonight](screenshot.png)

- Large text, and the line you are on swells up
- Background colors that keep drifting, with a slow wave
- Tick boxes, and a trophy when you finish a list
- Search across every list, and drag lines to reorder them
- Key sounds and calm music, generated in code
- Opens any `.txt` file under 5 MB and keeps its encoding and line endings

Your lists save themselves as plain `.txt` files in `Documents\Crossbar`. Other files save when you press Ctrl+S.

## Build

Crossbar needs Windows 10 or 11. It uses the C# compiler that comes with Windows, so there is nothing to install.

1. Run `build.cmd` to make `Crossbar.exe`.
2. Run `powershell -ExecutionPolicy Bypass -File make-shortcut.ps1` to add a desktop shortcut that also opens with Ctrl+Alt+N.

Run `test.cmd` to run the tests.

## Keys

| Key | What it does |
| --- | --- |
| F1 | Options |
| Ctrl+N | New list |
| Ctrl+F | Search and replace |
| Ctrl+Enter | Tick the current line |
| Ctrl+T | Add or remove a tick box |
| Alt+Left, Alt+Right | Switch list |
| Alt+Up, Alt+Down | Move the current line |
| Ctrl+Plus, Ctrl+Minus | Text size |

The `xp-version` folder holds an earlier, unfinished notepad with a Windows XP look.
