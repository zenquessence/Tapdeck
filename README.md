# Tapdeck

Tapdeck is a Windows soundboard (WPF, .NET 10). Sounds are tiles on a board, and every sound plays to two outputs at once.

## What it does

- Drag and drop WAV, MP3 or FLAC files onto the window to add sounds.
- Two outputs, a monitor and a cable. Every sound plays to both. If the cable is set to the same device as the monitor, the cable stays silent.
- Per-sound volume and a play mode: Overlap (plays can stack) or Restart (the earlier play fades out as the new one starts).
- Restart and Stop All fade the sound out over 5 ms.
- Global hotkeys per sound, plus one for Stop All. With no modifier (Ctrl, Alt, Shift, Win) only F1 to F24 and the numpad keys are accepted.
- Profiles are JSON files. Use New, Open, Save and Save As from the profile menu.
- App settings (devices, Stop All hotkey, last profile) are stored in `%APPDATA%\Tapdeck\settings.json`.

## Requirements

- Windows.
- A virtual audio cable, such as VB-Cable, if you want to use the cable output. Tapdeck does not include one.
- To build: the .NET 10 SDK.

## Build and run

```
dotnet build Tapdeck.slnx
dotnet run --project src/Tapdeck.App
dotnet test --solution Tapdeck.slnx
```

`global.json` selects the Microsoft.Testing.Platform runner for `dotnet test`, so the solution is passed with `--solution`.

## License

MIT. See [LICENSE](LICENSE).
