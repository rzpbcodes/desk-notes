# DeskNotes

Simple sticky notes for the Windows desktop: pin tasks and reminders where you can see them.
Small, fast, nothing else to install. Works on Windows 10 and 11.

## Install

Download `DeskNotes-Setup.exe` from the [latest release](https://github.com/rzpbcodes/desk-notes/releases/latest),
run it and click **Install**. You can choose to:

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
| Reminder | Bell button: pick "In 15 min", "In 1 hour", "Tomorrow 9 am" or a date and time |
| Keep a note above other windows | Pin button |
| Fold a note to its title bar | Chevron button, or double-click the top bar |
| Minimize a note to the tray | `—` button; bring it back from the tray icon |
| Hide or show all notes | `Ctrl+Alt+H` (or the tray menu), e.g. before screen-sharing |
| Colour and options | `⋯` button, or right-click the top bar |
| Move / resize | Drag the top bar / drag the left, right or bottom edge |
| Delete | Bin button; restore from tray icon > Recently deleted |
| Bring all notes back | Click the tray icon, or open DeskNotes again |
| One particular note | Tray icon menu > Notes |

Pasting `- [ ] item` or `[x] item` lists turns them into task boxes.

**Reminders.** Set from a task line, the reminder is about that task. When it is due a card appears in the
bottom-right corner (with a sound) and stays until you choose **Tick off**, **Snooze 10 min**, **Open note** or
**Dismiss**. A note with a reminder shows an orange bell. Reminders that came due while DeskNotes was closed
appear as "Missed" when it starts.

**Keep notes on the desktop** (on by default; tray menu or `⋯` menu). Notes stay visible when you show the
desktop with `Win+D`, and otherwise sit among your windows as usual.

**Recently deleted.** The last 30 deleted notes are kept for 30 days. Tray icon > Recently deleted > pick one to restore it.

Notes are saved as you type to `%APPDATA%\DeskNotes\notes.json` (previous save kept as `notes.json.bak`),
deleted notes to `deleted.json` and options to `settings.json` in the same folder.

## Build

Needs only Windows: it uses the C# compiler that ships with the .NET Framework.

```powershell
.\build.ps1
```

Output in `dist\`:

- `DeskNotes.exe` — the app on its own (portable; runs from any folder)
- `DeskNotes-Setup.exe` — the installer to share; it contains the app

Source is in `src\`: `DeskNotes.cs` (the app), `Reminders.cs` (reminder dialog and pop-up),
`Setup.cs` (the installer), `Common.cs` (shared by app and installer).

If DeskNotes is running from `dist\` while you build, its `.exe` is moved aside as `DeskNotes.exe.old`;
restart DeskNotes to use the new build.
The version number is `Product.Version` in `src\Common.cs`.
