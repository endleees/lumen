# Lumen

A compact file and app launcher for Windows 11 x64. Press **Alt + Space**, type part of a name, and hit **Enter**.

[Download for Windows x64](https://github.com/endleees/lumen/releases/latest/download/Lumen-Windows-x64.zip) · [Руководство на русском](docs/guide.ru.md) · [MIT license](LICENSE)

![Lumen with four quick-access folders below the search field](docs/lumen.png)

## Run

1. Extract the entire ZIP into a folder.
2. Keep `Lumen.exe`, `spotcore.dll` and `lumen_glass.dll` together. Replace all three when updating, then launch `Lumen.exe`.
3. Press **Alt + Space** to toggle search. Try `report pdf` or `отчёт pdf`. Words can appear in any order.

Lumen runs from the notification area and uses .NET Framework 4.8. The search engine also needs the Microsoft Visual C++ x64 runtime (`VCRUNTIME140.dll`). Right-click the star to quit before updating. The portable build is unsigned. Startup with Windows is optional.

While Lumen runs, its default shortcut takes over the Windows system menu shortcut. If that combination is busy, Lumen tries **Ctrl + Alt + Space** and **Ctrl + Shift + Space**. The active shortcut appears in the search bar.

## Language

Open **Settings → Search → Language** or press **Ctrl + ,** and use the first dropdown. Choose English, Русский, Español, Português (Brasil), Français, Deutsch, 简体中文 or 日本語. Changes apply immediately and preserve the search query.

**Automatic** follows the Windows display language at startup and uses English when there is no match. All translations are built into the app. Windows file and color dialogs follow the operating system language.

## Search and actions

Lumen keeps a local index in memory. It starts with Desktop, Downloads, Documents, Pictures, Music, Videos and Start menu shortcuts. Add or remove folders under **Settings → Search**. Network shares, hidden and system files, cloud-only placeholders and directory links are skipped.

Search shows up to 50 results. Within the same kind of match, local Windows executables come first, followed by shortcuts targeting those programs. Typing `lumen` puts `Lumen.exe` and its shortcut ahead of a folder named `Lumen`. Typing a full filename such as `lumen.pdf` still puts that document first.

Lumen checks executable types and local shortcut targets during indexing. It reads embedded icons in the background for matching apps without starting them. If an icon is missing, the usual outline remains. Launching a shortcut keeps its arguments and working directory.

To check for duplicates, select a file and press **Ctrl + D**. Lumen compares indexed files of equal size byte by byte. It leaves the originals and copies in place.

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

## HyperGlass and animations

![Lumen showing a Windows application icon and a glass highlight over a synthetic background with sample results](docs/hyperglass.png)

Enable **Settings → Background → HyperGlass** for a live refractive background and a glass selection that follows the highlighted result. The renderer is [rf-glass from RustyFiles 1.3.5](https://github.com/gelenmedya/rustyfiles/tree/v1.3.5/crates/rf-glass). Adjust frost, tint, edge refraction, saturation and surface wash independently. Turning it off restores your previous wallpaper and transparency.

HyperGlass is off by default. While the window is visible it processes monitor frames locally on the GPU. Lumen never saves or sends those frames and detaches the renderer when hidden. If Windows cannot exclude Lumen from just its own capture session, the fallback can hide Lumen in screenshots, recordings and screen sharing. Turn off HyperGlass when sharing in that case. If the renderer is unavailable, the window stays opaque.

**Settings → View → Smooth animations** controls opening, settings transitions, results and selection. Lumen also honors the Windows animation setting.

## Build and test

Use Windows x64, PowerShell, .NET Framework 4.8 with WPF, and [Blood](https://github.com/anomalyco/blood) 0.0.28. Put `blood.exe` on PATH. If Blood cannot find Clang, set `$env:BLOOD_CC` to the full path to `clang.exe`.

```powershell
git clone https://github.com/endleees/lumen.git
Set-Location lumen
.\build.ps1 -Test
.\bin\Lumen.exe
```

The basic build produces `bin/Lumen.exe` and `bin/spotcore.dll`. The test switch runs the Blood tests, type checker and linter, then exercises the WPF window, index updates and native calls. Use `-UseExistingEngine` for UI-only rebuilds after a full build.

To build the full release, install the x64 MSVC Rust toolchain, Visual Studio C++ Build Tools and the Windows SDK, then run `.\build.ps1 -WithGlass -Test`. Cargo uses [glass/Cargo.lock](glass/Cargo.lock) and downloads dependencies on the first build. The third file is `bin/lumen_glass.dll`. Tests use synthetic pixels for the renderer and do not capture your desktop.

- [engine/lib.blood](engine/lib.blood) ranks UTF-16 filenames and returns the best matches.
- [Index.cs](Index.cs) watches folders, builds snapshots and checks duplicates.
- [LocalApps.cs](LocalApps.cs) identifies local applications. [AppIcons.cs](AppIcons.cs) loads and caches their icons.
- [Host.cs](Host.cs) handles Windows integration and the native search interface.
- [Lumen.xaml](Lumen.xaml), [Launcher.cs](Launcher.cs) and [View.cs](View.cs) implement the search window.
- [Palette.cs](Palette.cs) and [AppearanceControls.cs](AppearanceControls.cs) manage appearance.
- [HyperGlass.cs](HyperGlass.cs) places a DirectComposition surface behind WPF. [glass](glass) connects it to rf-glass. [Motion.cs](Motion.cs) animates the interface.
- [I18n.cs](I18n.cs) loads the embedded [translations](languages). The language preference is stored separately in `language.txt`.

## Contributing

Run `.\build.ps1 -Test` before opening a pull request. For UI changes, include a screenshot with sample filenames. For search changes, add a small case to [engine/lib_tests.blood](engine/lib_tests.blood).

For translations, use [en.txt](languages/en.txt) as the reference. Keep the keys and `{0}` placeholders intact and save the file as UTF-8. For a new locale, add its code and native name to `I18n.cs`. Tests check all translations and switch the interface while a search is active.

Lumen is available under the [MIT license](LICENSE). See [third-party notices](THIRD-PARTY-NOTICES.txt) for the Blood runtime, rf-glass and its dependencies.
