# Implementation Plan: Tapdeck (Tasks 6 to 10)

Tapdeck is a Windows soundboard: WPF (MVVM), .NET 10, NAudio 3.4.0. Tasks 1 to 5 are complete and green (662 tests): solution scaffold and dark theme, Core models and JSON stores, clip decoding, the output mixer, and the WASAPI engine with device dropdowns and the warnings strip. This file covers the remaining tasks. Task numbers continue from 6 so reports line up with the approved plan.

## Overview

Five tasks remain, run strictly one after another. Each task ends with a manual test for the user and a stop for review.

## Task Dependency Graph

```json
{
  "waves": [
    { "id": 0, "tasks": ["6"] },
    { "id": 1, "tasks": ["7"] },
    { "id": 2, "tasks": ["8"] },
    { "id": 3, "tasks": ["9"] },
    { "id": 4, "tasks": ["10"] }
  ]
}
```

## Standing rules (apply to every task)

- Execute exactly ONE top-level task per request. When it is done, STOP and wait for the user's review. Never start the next task.
- Workspace root is `D:\SoundAhh`. A `.git` folder exists: do not touch it, and do not run git commands.
- No features beyond the approved plan. Use NAudio 3.x APIs only (WasapiPlayer, `Span<float>` providers).
- Credit-saving rules from the user:
  - No mutation testing, no repeated or stress test runs, no extra probes (no scratch projects, no new reflection dumps, no device probes).
  - Write focused tests only for the behavior in the task. Do not re-test earlier tasks.
  - Run `dotnet build` and `dotnet test` ONCE, at the end of the task. Rerun only if something fails, and only for what failed.
  - Do NOT launch the app, take screenshots, or drive the UI with UI Automation. The user tests the UI manually.
  - The final task report is under 15 lines: what was built (key files), test counts per project, how the user can try it manually, deviations or open questions. No tables of detail.
- Quality bar: build has 0 warnings and 0 errors (warnings are errors), all tests pass. If a test seems wrong, find the cause and say so in the report. Do not loosen assertions to get green.
- Stay within what the task asks. If a requirement is ambiguous in a way that changes behavior, ask the user instead of guessing.

## Compact layout (the user's request, applies to Task 6 and everything after it)

- Default window size 760 x 480. Minimum size 600 x 400. Nothing may clip at the minimum size. Wrap the top bar (use a `WrapPanel`) so controls drop to a second row instead of clipping.
- Tighter top bar and padding, smaller dropdowns (about 170 px wide, smaller padding), slightly smaller type (body 13, title 16), smaller button padding, tighter warnings strip.
- Smaller sound tiles so at least 4 columns fit at the default width. Use tiles of about 150 x 82 with a 5 px margin (160 px pitch, which gives 4 columns at 760 px and 3 at 600 px) and a wrapping grid inside a vertical-only scroll viewer.
- Every later UI addition (edit panel, hotkey capture, profile commands) must fit this compact layout and must not clip at 600 x 400. Content that can be taller than the window must scroll.

## Working notes (to avoid wasted tool calls)

- Shell output is sometimes dropped or garbled when several commands run in one call, or when a result file name was already read earlier in the session. Write results to a NEW uniquely named file in `%TEMP%` and read that file. Keep result files out of the repo and delete them at the end. For anything slow, use `Start-Process ... -RedirectStandardOutput` and poll. Do not wrap a long command in a single call.
- `dotnet test` uses Microsoft.Testing.Platform (see `global.json`). Use `dotnet test --project <path>` and `--filter-method "*Name*"`. A plain `dotnet test` from the repo root runs everything.
- xUnit v3 analyzers are errors: pass `TestContext.Current.CancellationToken` to calls that take a token (xUnit1051), do not block on tasks in tests (xUnit1031), and await `Assert.ThrowsAsync` (xUnit2021). No duplicate `InlineData` rows.
- WPF projects do not get `System.IO` as an implicit using: add `using System.IO;` where needed (including `Tapdeck.App.Tests`).
- Tests that need a clip result can build one with `new PreloadedClip(id, path, new float[4])`. That constructor is internal, so add `<InternalsVisibleTo Include="Tapdeck.App.Tests" />` to `src/Tapdeck.Audio/Tapdeck.Audio.csproj` (an item, so the architecture test on that project file still passes).
- Existing building blocks to reuse: `IAudioEngine`, `FakeAudioEngine` (tests), `IUiDispatcher` and `ImmediateDispatcher`/`QueueDispatcher`, `WarningsViewModel.Set/Clear` (keyed warnings, dismissible option, action button), `SettingsSession.UpdateAsync`, `OutputSelectorViewModel`, `StartupLoader`/`StartupState`, `HotkeyRules`, `HotkeyKeyNames`, `HotkeyGesture`, `ProfileStore`, `Profile`/`SoundEntry`/`PlaybackMode`.
- Task 4 mixer and Task 5 engine are done. `RetriggerMode` (Audio) maps from `PlaybackMode` (Core) in the App. `AudioConstants.StopFadeMilliseconds` is the single fade constant.

## Tasks

- [x] 6. Sound grid, drag and drop, click to play, broken state, Stop All button, compact layout
  - Objective: the first audible slice, in the compact layout described above.
  - Compact pass first: window 760x480 / min 600x400, typography and padding, dropdown size and padding in `Theme/ComboBox.xaml` and the selector template, top bar as a `WrapPanel` (title block, Monitor, Cable, Stop All), warnings strip margins and padding, empty state margins.
  - `Services/SupportedAudioFiles`: `.wav`, `.mp3`, `.flac`, case-insensitive; blank or extensionless paths are not supported.
  - `ViewModels/SoundTileViewModel`: built from a `SoundEntry` (id, name, file path, volume, `PlaybackMode`, hotkey kept for later tasks). States `Loading`, `Ready`, `Broken`, with a short status text per failure kind (File not found / Can't read this file / File is in use / Too large to load) and a tooltip with the full message, the path, and a relink hint. `TriggerCommand` plays only when `Ready` (`engine.Play(id, volume, mode mapped to RetriggerMode)`; new sounds use volume 1.0 and Overlap) and does nothing when `Loading` or `Broken`. `ReplaceFileCommand` takes the dropped paths, uses the FIRST supported file, and calls `engine.LoadClipAsync(sameId, newPath)`. On success the tile becomes Ready on the new path and keeps its name, volume, mode and hotkey. On failure (or when no dropped file is supported) the tile is left exactly as it was and a dismissible warning explains why. A failed relink never removes the old clip.
  - Trigger flash: about 150 ms, driven by `TimeProvider` (`CreateTimer`, restart the timer on each trigger, clear the flag through `IUiDispatcher.Post`) so tests can control time. Add a small `ManualTimeProvider` to the test project instead of a new package.
  - `MainViewModel`: `Sounds` collection built from the startup profile (tiles start Loading), `HasSounds`, `SoundCountText` and `ProfileSummary` that update when the collection changes, `AddFilesAsync(IReadOnlyList<string>)` and `AddFilesCommand` (one tile per supported file, default name = file name without extension, duplicates allowed, tiles appear at once as Loading and load in parallel), `StopAllCommand` (`engine.StopAll()`), optional `TimeProvider` constructor parameter. Startup tiles load in `InitializeAsync` after both outputs are up. Unsupported dropped files give one dismissible warning (key `files-skipped`) naming up to 3 files plus a count; a drop with nothing skipped clears it.
  - `Behaviors/FileDrop` attached properties: `Command` (receives `string[]`) and read-only `IsDragOver`. Accept any file drop with the Copy effect so unsupported files can be reported instead of silently refused. The tile's drop handler marks the event handled so the window does not also add the file. No code-behind.
  - XAML: a `Theme/Tiles.xaml` tile button style (name on up to two lines, status line, hover, keyboard focus ring, Loading dimmed, Broken with a red border and red status text, flash highlight, drag-over highlight), `DataTemplate` for the tile, a wrapping grid in a vertical-only scroll viewer, the empty state shown only while there are no sounds, a non-hit-testable drop overlay on the content area while files are dragged over the window, and the Stop All button enabled. Keep the existing `Theme` dictionary merge pattern in `App.xaml`.
  - Focused tests (App.Tests, using `FakeAudioEngine` extended with load results, a load gate, and recorded plays and stop-all calls): supported-file filter; adding files creates one tile per supported file with default names and engine loads; tiles are Loading until the load finishes, then Ready; counts and summary update; unsupported files are skipped with one warning and a later clean drop clears it; a failed load makes a Broken tile with a reason; relink fixes a Broken tile and keeps its name; a bad relink on a Ready tile keeps the old path and state and warns; relink with only unsupported files makes no engine call; relink uses the first supported file; trigger plays with the tile's volume and mode, and does nothing for Loading or Broken tiles; flash sets and clears with the manual clock and restarts on a second trigger; Stop All calls the engine; startup tiles load in `InitializeAsync`.
  - Manual test for the user: drop WAV, MP3 and FLAC files on the window, click a tile and hear it on the monitor, check the cable with the CABLE Output level meter or Discord's mic test (not "Listen to this device"), rename a file and restart to see a Broken tile, drop a file on it to relink, resize to 600 x 400 and confirm nothing clips and the top bar wraps.
  - Finish: build once, test once, then the report (under 15 lines). Then STOP.

- [x] 7. Edit panel: name, volume, overlap or restart, remove
  - Objective: per-sound settings, honored by the engine, in a panel that fits the compact layout.
  - Right-click on a tile selects it and opens the edit panel directly (no intermediate menu). Esc or a close button hides it. Selecting another tile rebinds the panel. The panel is narrow (about 240 px), scrolls vertically when taller than the window, and must not clip at 600 x 400 (the grid simply gets fewer columns).
  - Contents: name text box, volume slider with a percent label (0 to 100, stored as 0.0 to 1.0, linear gain), an Overlap | Restart segmented toggle, the file path with the broken reason when applicable, and Remove. A hotkey area is added in Task 8, so leave room for it.
  - Volume and mode changes apply to the next trigger, not to voices already playing. Remove calls `engine.RemoveClip(id)`, takes the tile out of the grid, and closes the panel.
  - Style the text box, slider and segmented toggle for the dark theme in the compact size.
  - Focused tests: edits update the tile; the new volume and mode reach `engine.Play`; Remove removes the clip from the engine and the tile from the collection; changing selection rebinds cleanly; the panel closes on Remove.
  - Manual test for the user: set one sound to Restart and mash it (the old play fades in 5 ms with no click), set another to Overlap and hear it stack, lower a sound's volume and hear it on both outputs, remove a sound.
  - Finish: build once, test once, report (under 15 lines). Then STOP.

- [ ] 8. Global hotkeys and the stop-all hotkey
  - Objective: hotkeys that work from any application, following the approved modifier rule.
  - `Services/IHotkeyService` and `HotkeyService`: a message-only `HwndSource` (parent `HWND_MESSAGE`) handling `WM_HOTKEY`, `DllImport` with `SetLastError`, an ID pool, `MOD_NOREPEAT`. API: `Apply(bindings)` returning a result per binding (`Registered`, `InUse` for error 1409, `Invalid`, `DuplicateInApp`), `Suspend()`, `Resume()`. `WM_HOTKEY` raises the same action as a click.
  - Rules. Validate every gesture with `HotkeyRules` before calling the OS. With at least one modifier any real key is allowed. With no modifier only F1 to F24 and numpad keys are allowed. Everything else is rejected with a warning that explains the rule. This applies to per-sound hotkeys and to the stop-all hotkey. Resolve the stored key name to a virtual-key code with `Enum.TryParse<Key>(ignoreCase)` and `KeyInterop.VirtualKeyFromKey`; a name that does not resolve is `Invalid`. At capture time an invalid gesture is not applied. An invalid gesture loaded from a profile or settings is kept but not registered, with a warning (do not delete it).
  - Duplicates are detected before the OS call: the first binding wins and the other gets "already assigned to <sound>". Error 1409 gives "in use by another application". Warnings are keyed (for example `hotkey:<soundId>`, `hotkey:stopall`) so they clear when the conflict resolves.
  - Hotkey capture control: handles `PreviewKeyDown`, ignores modifier-only presses, clears on Backspace or Delete, cancels on Esc, calls `Suspend()` when it gets focus and `Resume()` when it loses it (a registered hotkey swallows its own keystroke, so capture must suspend everything). Add it to the edit panel from Task 7, and add a stop-all hotkey capture to the top bar in the compact layout (it must wrap, not clip). The stop-all hotkey is stored in app settings through `SettingsSession`.
  - Tile badges show `HotkeyGesture.ToDisplayString()` where it fits in the compact tile.
  - Focused tests: gesture to modifier and virtual-key mapping; the no-modifier rule at the service and capture level (F5 alone and NumPad5 alone accepted, "A" alone rejected, Ctrl+A accepted); duplicates (first wins); a conflict raises a keyed warning and fixing it clears it; Suspend and Resume re-evaluate; applying a changed profile reapplies; capture suspends hotkeys. One real-OS test: register an obscure combination (for example Ctrl+Alt+Shift+F24) and confirm a second registration from another window handle returns error 1409.
  - Note for the report: numpad digit hotkeys only fire while NumLock is on, because Windows delivers them as VK_NUMPADn only then.
  - Manual test for the user: assign hotkeys, minimize the app, press them in another program and hear the sound, press the stop-all key during playback, try plain "A" and see the rejection, register a combination in another app first and see the conflict warning.
  - Finish: build once, test once, report (under 15 lines). Then STOP.

- [ ] 9. Profile commands, dirty tracking and lifecycle
  - Objective: the complete save and load flow.
  - `ProfileSession` holds the current profile, its path and a dirty flag. New, Open, Save and Save As go through `IDialogService` (open and save file dialogs, and a Save / Don't Save / Cancel prompt). Profile commands must fit the compact top bar without clipping at 600 px: a single small "Profile" menu button (New, Open, Save, Save As) next to the profile name is preferred, or small buttons that wrap. The title or summary shows a dirty marker.
  - Any add, remove, rename, volume, mode or hotkey change sets the dirty flag. Save As clears it. A profile saved through `ProfileStore` keeps absolute paths and the current ids.
  - Opening a profile: `StopAll`, remove the old clips from the engine, unregister the old hotkeys, load the new tiles in parallel, reapply hotkeys. A failed open shows an error and keeps the current profile unchanged. The last-opened profile path is saved in settings and restored at startup (this already works through `StartupLoader`; keep a missing last profile starting untitled with a notice). Closing the window with unsaved changes asks first; Cancel keeps the app open.
  - Focused tests: dirty flag follows each kind of edit; Save As clears it; Open with unsaved changes prompts and Cancel aborts; Open swaps clips and hotkeys cleanly; a bad file leaves the session unchanged; last profile path is saved after Open and Save As; New starts an empty untitled profile after the prompt.
  - Manual test for the user: build a board, save it, close, reopen and see it restored with hotkeys working, open a second profile and switch, close with unsaved changes and test each prompt button.
  - Finish: build once, test once, report (under 15 lines). Then STOP.

- [ ] 10. Polish and shutdown
  - Objective: a finished, consistent app that exits cleanly. No screenshots and no app launches by the agent: the user does the visual and device checks.
  - Dark title bar through `DwmSetWindowAttribute` (immersive dark mode) when the window is created.
  - A spacing and typography pass using the compact sizes at 760 x 480 and 600 x 400, reasoning from the layout rather than by running it. Finish hover, pressed, focus, disabled, broken, loading and flash states where they are still missing. Check keyboard focus order and visible focus rings for the top bar, tiles, edit panel and warnings strip.
  - On exit dispose the engine and unregister all hotkeys. Make sure no fire-and-forget operation can throw unobserved: every failure becomes a Broken tile or a warning (including the `SelectedChoice` setter path and the `AsyncRelayCommand` entry points).
  - Write each output player's reported latency (`LatencyMilliseconds`, `LowLatencyActive`) to Debug output when the output starts.
  - Add regression tests only for anything fixed in this task. Do not rerun earlier suites repeatedly.
  - Manual checklist for the user (include it in the report, short): both outputs play together; same device for both gives the cable-off warning; disable the cable device in Windows Sound settings and see the warning with Retry, re-enable it and press Retry; a missing device at launch gives the right fallback and warning; a broken file relinks; a hotkey conflict warns and a plain-letter hotkey is rejected; overlap and restart behave; Stop All fades; profile save and load round-trips; resizing to 600 x 400 clips nothing; closing the app leaves no stray process.
  - Finish: build once, test once, final report (under 15 lines). Then STOP.

## Notes

- Stop after every top-level task and wait for the user's review.
- Numpad digit hotkeys only fire while NumLock is on (Task 8 report note).
