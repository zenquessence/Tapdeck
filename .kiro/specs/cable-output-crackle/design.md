# Cable Output Crackle Bugfix Design

## Overview

Audio on the cable output crackles, while the monitor output and a media player into the same device are clean. Both outputs receive identical samples from identical mixers, so the defect is in how the cable's WASAPI player is set up. The fix gives the cable output NAudio's stock shared-mode player settings and leaves the monitor output exactly as it is. To do that, the output role is passed down to the player factory, and a small settings type decides what each role gets.

## Glossary

- **Cable output**: the `AudioOutput` with role `OutputRole.Cable`, normally on CABLE Input.
- **Monitor output**: the `AudioOutput` with role `OutputRole.Monitor`.
- **Stock settings**: what `new WasapiPlayerBuilder().WithDevice(device).Build()` uses. NAudio documents event sync as the default and 200 ms as the default latency. No MMCSS elevation is applied.
- **MMCSS**: the Windows Multimedia Class Scheduler Service, which raises the audio thread's priority.
- **Player settings**: the buffer length and MMCSS task name that `WasapiOutputPlayer` passes to the builder.

## Bug Details

### Bug Condition

The bug shows when a sound plays on an output whose role is Cable. The cable player is built with an explicit 30 ms buffer and MMCSS "Pro Audio", which a standard player does not use.

```
FUNCTION isBugCondition(output)
  INPUT: output, a running AudioOutput
  OUTPUT: boolean
  RETURN output.Role = Cable
         AND (output.Player.LatencyMilliseconds = 30 OR output.Player.MmcssTaskName = "Pro Audio")
END FUNCTION
```

### Examples

- A WAV played from a tile on a cable output set to CABLE Input crackles at 100% volume. Expected: clean.
- The same tile at 30% volume still crackles. Expected: clean.
- The same file in a media player into CABLE Input, listened to through "Listen to this device": clean.
- The same tile on the monitor output: clean. This must not change.

## Expected Behavior

### Preservation Requirements

- The monitor output keeps event sync, a 30 ms buffer, and MMCSS "Pro Audio" (3.1).
- Low latency stays unrequested on both outputs (3.2).
- The mixer's format, sample rate, and clamping are untouched (3.3).
- Device selection, fallback, same-device, removal, and retry behavior and statuses are untouched (3.4).

## Hypothesized Root Cause

### What was measured

I drove the real `OutputMixer` through a `WasapiPlayer` built the way `WasapiOutputPlayer` builds it, into CABLE Input, using a throwaway probe outside the repo.

| Item | Mixer | Player and device |
| --- | --- | --- |
| Format | 48000 Hz, 2 channels, 32-bit float | `OutputWaveFormat` is the same. CABLE Input's mix format is 48000 Hz, 2 channels, 32-bit float. |
| Channels | 2 | 2. No channel conversion. |
| Sample rate | 48000 | 48000. Both the cable and the monitor candidates on this PC are 48 kHz stereo (only the ACOME A10 devices differ), so no clip is resampled for the cable. |
| Clipping | No sample above 1.0, no NaN or infinity | Not applicable |
| Underruns | `Read` called every 10.0 ms on average. Worst gap was 11 ms with MMCSS and 26.7 ms without. | 30 ms buffer in use, `LowLatencyActive` is false |

Low latency has never been requested, which is why disabling it changed nothing. The 30% volume test rules out clipping.

### What differs from a stock player

The probe also ran the stock builder. Only two settings differ from Tapdeck's cable player:

1. **Buffer length.** Tapdeck asks for 30 ms. The stock player uses 200 ms.
2. **MMCSS "Pro Audio" thread priority.** Tapdeck turns it on. The stock player does not.

Event synchronization is the NAudio default, so passing it explicitly changes nothing. The format, channel count, and rate are the same in both setups.

### What could not be measured

Recording CABLE Output to look for glitches did not work. Other audio was on the cable during every run: baseline peak 0.030 earlier, and 0.985 on the last run with nothing from the probe playing. I therefore have no measured proof of which of the two differences causes the crackle. I did not find a fault in the mixer or in the data it produces.

### Conclusion

The cable player's non-stock settings are the only difference between Tapdeck and a player known to sound clean on this device. The fix removes both differences for the cable output, as requested. Because I could not separate the two, the fix does not claim which one matters. Notes in tasks.md describe how to bisect later if the 200 ms cable delay is a problem.

## Correctness Properties

### Property 1: Fix Checking - cable output uses stock player settings

_For any_ output where the bug condition holds (role is Cable), the fixed code SHALL create the player with stock settings: no explicit buffer length and no MMCSS task name, so NAudio's defaults apply.

**Validates: Requirements 2.1, 2.2**

### Property 2: Preservation - monitor output settings unchanged

_For any_ output where the bug condition does not hold (role is Monitor), the fixed code SHALL create the player with a 30 ms buffer and MMCSS "Pro Audio", the same as before the fix.

**Validates: Requirements 3.1**

### Property 3: Preservation - engine behavior unchanged

_For any_ sequence of device selections and failures the existing engine tests cover, the fixed engine SHALL produce the same player creation order, statuses, and issues as before, with each output's role passed to the factory.

**Validates: Requirements 3.2, 3.3, 3.4**

The role has two values, and the behavior is a fixed mapping from role to settings, so each property is checked by example tests rather than property-based tests.

## Fix Implementation

### Changes Required

**File: `src/Tapdeck.Audio/Output/IOutputPlayer.cs`**
- Change `IOutputPlayerFactory.Create(string deviceId)` to `Create(string deviceId, OutputRole role)`.

**File: `src/Tapdeck.Audio/Output/AudioOutput.cs`**
- Add a `role` parameter to `AudioOutput.Start` and pass it to `factory.Create(device.Id, role)`.

**File: `src/Tapdeck.Audio/AudioEngine.cs`**
- In `StartOutputAsync`, pass `role` to `AudioOutput.Start`.

**File: `src/Tapdeck.Audio/Output/WasapiPlayerSettings.cs` (new)**
- `internal sealed record WasapiPlayerSettings(int? LatencyMilliseconds, string? MmcssTaskName)`.
- `static WasapiPlayerSettings For(OutputRole role)`: Monitor returns `(30, "Pro Audio")`. Cable returns `(null, null)`, meaning NAudio's defaults.

**File: `src/Tapdeck.Audio/Output/WasapiOutputPlayer.cs`**
- `WasapiOutputPlayerFactory.Create(deviceId, role)` builds the player with `WasapiPlayerSettings.For(role)`.
- In `Start`, build with `WithDevice` always. Call `WithEventSync()`, `WithLatency(n)` and `WithMmcssThreadPriority(name)` only when the settings carry a value. Remove the `LatencyMilliseconds` and `MmcssTaskName` constants from the player and move them into the settings type.
- Update the class summary: the cable role uses stock settings, the monitor role keeps the low-delay settings. Keep the Debug line, and print the settings in effect.

**File: `tests/Tapdeck.Audio.Tests/Fakes/FakeDevices.cs`**
- Update `FakeOutputPlayerFactory.Create` to take the role and record it on `FakeOutputPlayer`. Keep the log text (`create:{deviceId}`) unchanged so existing log assertions still hold.

## Testing Strategy

### Validation Approach

Two phases. First, show on unfixed code that the cable role maps to non-stock settings. Then show the fix changes the cable and nothing else. The real device sound cannot be asserted in an automated test, so the final check is the user listening.

### Exploration Test

Assert `WasapiPlayerSettings.For(OutputRole.Cable)` has no latency and no MMCSS task. It is added first with both roles returning today's values (a behavior-preserving seam), so it fails on unfixed code and passes after the fix.

### Fix Checking

- `For(Cable)` returns null latency and null MMCSS (Property 1).
- The engine passes `OutputRole.Cable` to the factory for the cable device and `OutputRole.Monitor` for the monitor device, observed through the fake factory (2.2).

### Preservation Checking

- `For(Monitor)` returns 30 ms and "Pro Audio" (Property 2). It passes before and after the fix.
- The existing Audio test suite passes unchanged apart from the fake's signature (Property 3).

### Integration and Manual Check

Build once and test once at the end. The user then plays the same file through Tapdeck and through a media player into CABLE Input with "Listen to this device" and compares them. The monitor should sound as before.
