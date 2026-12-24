# DeskNotes

Simple sticky notes for the Windows desktop: pin tasks and reminders where you can see them.
Small, fast, nothing else to install. Works on Windows 10 and 11.

## Install

Run `DeskNotes-Setup.exe` and click **Install**. You can choose to:

- start DeskNotes when Windows starts
- add a desktop shortcut
- open DeskNotes when setup finishes

It installs for the current user only (no admin rights needed) into `%LOCALAPPDATA%\Programs\DeskNotes`,
adds DeskNotes to the Start menu, and lists it in **Settings > Apps** so it can be uninstalled from there.
Uninstalling keeps your notes.

For a silent install (startup and desktop shortcut on): `DeskNotes-Setup.exe /S`

> The installer is not code-signed, so Windows SmartScreen may show "Windows protected your PC" the first time.
> Click **More info > Run anyway**.

## Use

| Action | How |
|---|---|
| New note | `+` on a note, `Ctrl+N` inside a note, or `Ctrl+Alt+N` from anywhere |
| Task box on a line | `Ctrl+T` or the checkbox button (works on several selected lines) |
| Tick a task off | Click its box |
| Next task | `Enter` on a task line; `Enter` on an empty task ends the list |
| Keep a note above other windows | Pin button |
| Fold a note to its title bar | Chevron button, or double-click the top bar |
| Minimize a note to the tray | `—` button; bring it back from the tray icon |
| Colour, Start with Windows | Colour button, or right-click the top bar |
| Move / resize | Drag the top bar / drag the left, right or bottom edge |
| Delete | Bin button (asks first if the note has text) |
| Bring all notes back | Click the tray icon, or open DeskNotes again |
| One particular note | Tray icon menu > Notes |

Pasting `- [ ] item` or `[x] item` lists turns them into task boxes.

Notes are saved as you type to `%APPDATA%\DeskNotes\notes.json`; the previous save is kept as `notes.json.bak`.

## Build

Needs only Windows: it uses the C# compiler that ships with the .NET Framework.

```powershell
.\build.ps1
```

Output in `dist\`:

- `DeskNotes.exe` — the app on its own (portable; runs from any folder)
- `DeskNotes-Setup.exe` — the installer to share; it contains the app

Source is in `src\`: `DeskNotes.cs` (the app), `Setup.cs` (the installer), `Common.cs` (shared by both).
The version number is `Product.Version` in `src\Common.cs`.
