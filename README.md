# Lumen

A compact file and app launcher for Windows 11 x64. Press **Alt + Space**, type part of a name, and hit **Enter**.

[Download for Windows x64](https://github.com/endleees/lumen/releases/latest/download/Lumen-Windows-x64.zip) · [Руководство на русском](docs/guide.ru.md) · [MIT license](LICENSE)

![Lumen with four quick-access folders below the search field](docs/lumen.png)

## Run

1. Extract the entire ZIP into a folder.
2. Keep `Lumen.exe` and `spotcore.dll` together. Launch `Lumen.exe`.
3. Press **Alt + Space** to toggle search. Try `report pdf` or `отчёт pdf`. Words can appear in any order.

Lumen uses .NET Framework 4.8 and runs from the notification area. Right-click the star to quit before updating. The portable build is unsigned. Startup with Windows is optional.

While Lumen runs, its default shortcut takes over the Windows system menu shortcut. If that combination is busy, Lumen tries **Ctrl + Alt + Space** and **Ctrl + Shift + Space**. The active shortcut appears in the search bar.

## Language

Open **Settings → Search → Language** or press **Ctrl + ,** and use the first dropdown. Choose English, Русский, Español, Português (Brasil), Français, Deutsch, 简体中文 or 日本語. Changes apply immediately and preserve the search query.

**Automatic** follows the Windows display language at startup and uses English when there is no match. All translations are built into the app. Windows file and color dialogs follow the operating system language.

## Search and actions

Lumen keeps a local index in memory. It starts with Desktop, Downloads, Documents, Pictures, Music, Videos and Start menu shortcuts. Add or remove folders under **Settings → Search**. Network shares, hidden and system files, cloud-only placeholders and directory links are skipped.

Search ranks names and shows up to 50 results. To check for duplicates, select a file and press **Ctrl + D**. Lumen compares indexed files of equal size byte by byte. It leaves the originals and copies in place.

| Shortcut | Action |
| --- | --- |
| ↑ / ↓ | Select a result |
| Enter | Open the selection |
| Ctrl + Enter | Reveal in File Explorer |
| Ctrl + Shift + C | Copy the full path |
| Ctrl + K | Open the actions menu |
| Ctrl + D | Find exact copies |
| Ctrl + , | Open settings |
| Esc | Go back or hide Lumen |

For a single search bar, turn off **View → Quick access** in settings. The **Theme** and **Background** tabs control colors, wallpaper and transparency. Preferences live in `%LOCALAPPDATA%\Lumen`. Search terms and the index stay on the machine.

## Build and test

Use Windows x64, PowerShell, .NET Framework 4.8 with WPF, and [Blood](https://github.com/anomalyco/blood) 0.0.28. Put `blood.exe` on PATH. If Blood cannot find Clang, set `$env:BLOOD_CC` to the full path to `clang.exe`.

```powershell
git clone https://github.com/endleees/lumen.git
Set-Location lumen
.\build.ps1 -Test
.\bin\Lumen.exe
```

The build produces `bin/Lumen.exe` and `bin/spotcore.dll`. The test switch runs the Blood tests, type checker and linter, then exercises the WPF window, index updates and native calls. Use `-UseExistingEngine` for UI-only rebuilds after a full build.

- [engine/lib.blood](engine/lib.blood) ranks UTF-16 filenames and returns the best matches.
- [Index.cs](Index.cs) watches folders, builds snapshots and checks duplicates.
- [Host.cs](Host.cs) handles Windows integration and the native search interface.
- [Lumen.xaml](Lumen.xaml), [Launcher.cs](Launcher.cs) and [View.cs](View.cs) implement the search window.
- [Palette.cs](Palette.cs) and [AppearanceControls.cs](AppearanceControls.cs) manage appearance.
- [I18n.cs](I18n.cs) loads the embedded [translations](languages). The language preference is stored separately in `language.txt`.

## Contributing

Run `.\build.ps1 -Test` before opening a pull request. For UI changes, include a screenshot with sample filenames. For search changes, add a small case to [engine/lib_tests.blood](engine/lib_tests.blood).

For translations, use [en.txt](languages/en.txt) as the reference. Keep the keys and `{0}` placeholders intact and save the file as UTF-8. For a new locale, add its code and native name to `I18n.cs`. Tests check all translations and switch the interface while a search is active.

Lumen is available under the [MIT license](LICENSE). See [third-party notices](THIRD-PARTY-NOTICES.txt) for the Blood runtime.
