# Tapdeck

Tapdeck is a Windows soundboard (WPF, .NET 10). Sounds are tiles on a board, and every sound plays to two outputs at once.

## What it does

- Drag and drop WAV, MP3 or FLAC files onto the window to add sounds.
- Two outputs, a monitor and a cable. Every sound plays to both. If the cable is set to the same device as the monitor, the cable stays silent.
- A volume slider (0 to 100%) for each output, next to its device dropdown, that applies while you drag it. Per-sound volume and a play mode: Overlap (plays can stack), Restart (the earlier play fades out as the new one starts) or Loop (repeats until you trigger it again).
- Restart, Stop All and stopping a loop fade the sound out over 5 ms.
- Search by name in the top bar. Ctrl+F goes to it, Esc clears it. Sounds hidden by a search keep their hotkeys.
- Eight tile colors to tell sounds apart. Right-click a tile to pick one.
- Global hotkeys per sound, plus one for Stop All. With no modifier (Ctrl, Alt, Shift, Win) only F1 to F24 and the numpad keys are accepted.
- Profiles are JSON files. Use New, Open, Save and Save As from the profile menu. A profile with a looping sound needs Tapdeck 1.2.0 or later. Others also open in older versions, without the colors.
- Closing or minimizing the window hides Tapdeck to the system tray, so hotkeys and sounds keep working. Double-click the tray icon to open it. Its menu has Open, Stop All and Exit. Exit asks about unsaved changes first. Untick **Keep running in tray** in the top bar to make close exit and minimize use the taskbar instead. The tray icon stays either way.
- Only one copy runs at a time. Starting Tapdeck again shows the window of the running copy.
- App settings (devices, output volumes, Stop All hotkey, last profile, Keep running in tray) are stored in `%APPDATA%\Tapdeck\settings.json`.

## Download and install

Tapdeck v1.1.0 comes in two forms:

- **Tapdeck-Setup-1.1.0.exe**: the installer. Run it and follow the steps. It installs for your user only, needs no administrator rights, and adds a Start Menu entry. A desktop shortcut is optional. Tapdeck does not update itself, so to update, run a newer installer. Setup and the uninstaller ask you to exit Tapdeck first if it is running, which may be only a tray icon: right-click the icon and choose Exit. To remove it, use Windows Settings > Apps. Uninstalling keeps your settings and profiles.
- **Tapdeck-v1.1.0-win-x64.zip**: the portable version. Unzip it anywhere and run `Tapdeck.App.exe`. Nothing is installed.

Both are self-contained, so you do not need to install .NET. Windows 10 or later, 64-bit.

Tapdeck does not include a virtual audio cable. To use the cable output, install one such as [VB-Cable](https://vb-audio.com/Cable/) yourself, then pick it in the Cable dropdown.

## Requirements

- Windows. No .NET installation needed for the Setup or zip downloads.
- Optional: a virtual audio cable (such as VB-Cable) to send sounds to Discord or games.

## Building from source

- .NET 10 SDK
- [Inno Setup 6](https://jrsoftware.org/isinfo.php) (only for building the installer)

## Build and run

```
dotnet build Tapdeck.slnx
dotnet run --project src/Tapdeck.App
dotnet test --solution Tapdeck.slnx
```

`global.json` selects the Microsoft.Testing.Platform runner for `dotnet test`, so the solution is passed with `--solution`.

## Publish and build the installer
```
dotnet publish src/Tapdeck.App -c Release -r win-x64 --self-contained true -o D:\Tapdeck-release
ISCC installer\Tapdeck.iss
```
The installer script reads the published files from `D:\Tapdeck-release` and writes `D:\Tapdeck-Setup-1.1.0.exe`. Pass `/DSourceDir=...` or `/DOutputDir=...` to ISCC to change either folder.

See [CHANGELOG.md](CHANGELOG.md) for what changed in each version.

## License

MIT. See [LICENSE](LICENSE).
