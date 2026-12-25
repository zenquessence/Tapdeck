# Implementation Plan

## Overview

The cable output's WASAPI player is built with a 30 ms buffer and MMCSS "Pro Audio", which differs from NAudio's stock shared-mode player. The plan passes the output role down to the player factory, adds a settings type that maps role to player settings, proves on unfixed code that the cable role is non-stock, then switches the cable role to stock settings. The monitor role keeps today's settings. Build and test run once, at the end.

## Tasks

- [ ] 1. Write the exploration test for the bug condition
  - [ ] 1.1 Add the role plumbing and the settings seam without changing behavior
    - Add `WasapiPlayerSettings(int? LatencyMilliseconds, string? MmcssTaskName)` with `For(OutputRole role)`, returning 30 and "Pro Audio" for both roles
    - Change `IOutputPlayerFactory.Create` to take `OutputRole`, pass the role through `AudioOutput.Start` and `AudioEngine.StartOutputAsync`, and have `WasapiOutputPlayer` build from the settings
    - Update `FakeOutputPlayerFactory` to take the role and record it on `FakeOutputPlayer`, keeping the `create:{deviceId}` log text
    - _Requirements: 1.3, 2.2_
  - [ ] 1.2 Write the exploration test that fails on unfixed code
    - Assert `WasapiPlayerSettings.For(OutputRole.Cable)` has null latency and null MMCSS task name
    - Assert the engine passes `OutputRole.Cable` for the cable device and `OutputRole.Monitor` for the monitor device, using the fake factory
    - The settings assertion must fail now, because the seam still returns 30 and "Pro Audio" for the cable
    - _Requirements: 1.1, 2.1, 2.2_

- [ ] 2. Write the preservation tests before the fix
  - [ ] 2.1 Write the monitor preservation test
    - Assert `WasapiPlayerSettings.For(OutputRole.Monitor)` is 30 ms and "Pro Audio"
    - Run it against the seam from task 1.1: it must pass
    - _Requirements: 3.1_
  - [ ] 2.2 Confirm the existing Audio tests are the preservation check for the engine and mixer
    - Do not add new engine or mixer tests. The fake's `Create` signature change is the only edit to them
    - _Requirements: 3.2, 3.3, 3.4_

- [ ] 3. Fix the cable output player settings
  - [ ] 3.1 Make the cable role use stock settings
    - `For(OutputRole.Cable)` returns null latency and null MMCSS task name
    - In `WasapiOutputPlayer.Start`, call `WithDevice` always, and call `WithEventSync`, `WithLatency` and `WithMmcssThreadPriority` only for the values the settings carry. Do not call `WithLowLatency`
    - Move the latency and MMCSS constants into `WasapiPlayerSettings`, update the class summary, and keep the Debug line printing the settings in effect
    - _Requirements: 2.1, 2.2, 3.1, 3.2_
  - [ ] 3.2 Confirm the exploration test now passes and the preservation tests still pass
    - _Requirements: 2.1, 3.1_

- [ ] 4. Checkpoint: build once and test once
  - Run `dotnet build` once with 0 warnings and 0 errors, then `dotnet test` once for the whole solution. Rerun only what fails
  - Ask the user to listen as described in Notes
  - _Requirements: 2.1, 3.1, 3.2, 3.3, 3.4_

## Notes

- Cost of the fix: the cable output now uses NAudio's default 200 ms buffer, so a sound reaches CABLE Input about 170 ms later than before. The monitor is unchanged, so on the cable the sound arrives later than on the monitor.
- Bisecting later: the measurements could not show whether the buffer length or the missing MMCSS removes the crackle, because other audio was on CABLE Output during every recording. If the cable delay is a problem, set the cable role to the stock buffer with MMCSS on, then the reverse, and listen to each.
- Manual check for the user: play the same file through Tapdeck on the cable output and through a media player into CABLE Input with "Listen to this device", at the same system volume, and compare. Then play a tile on the monitor and confirm it sounds as before.
- Tests cannot assert the sound. They only pin which settings each role receives.
- The throwaway probe used for the measurements lives outside the repo and is not part of this plan.
