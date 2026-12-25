# Bugfix Requirements Document

## Introduction

Audio that Tapdeck sends to the cable output (CABLE Input) crackles. The same file played by a media player into CABLE Input is clean, and Tapdeck's own monitor output is clean. Turning low latency off did not help, and lowering the sound's volume to 30% did not help, so the cause is not clipping and not low latency. With Voicemeeter and Patchd closed, the media player still sounds clearly better than Tapdeck through the same "Listen to this device" path. This spec fixes the one thing that differs between Tapdeck's cable player and a standard shared-mode player.

## Bug Analysis

### Current Behavior (Defect)

The cable output opens its WASAPI player with a 30 ms buffer and MMCSS "Pro Audio" thread priority. NAudio's stock shared-mode player uses its default buffer and no MMCSS elevation. The monitor output uses the same non-stock setup.

1.1 WHEN a sound plays on the cable output THEN the system sends it through a player with a 30 ms buffer and MMCSS "Pro Audio" priority, and the audio in CABLE Input crackles
1.2 WHEN a sound plays on the cable output at a lowered volume THEN the system still produces crackle, so the defect is independent of signal level
1.3 WHEN the engine creates a player for an output THEN the system gives the player factory only the device id, so the cable output cannot be given different player settings from the monitor output

### Expected Behavior (Correct)

2.1 WHEN a sound plays on the cable output THEN the system SHALL send it through a shared-mode player that uses NAudio's stock settings (default buffer length, default synchronization, no MMCSS thread elevation), so the audio in CABLE Input is as clean as a standard player's
2.2 WHEN the engine creates a player for an output THEN the system SHALL tell the player factory which role (monitor or cable) the output has, so each role can get its own player settings

### Unchanged Behavior (Regression Prevention)

3.1 WHEN a sound plays on the monitor output THEN the system SHALL CONTINUE TO use event synchronization, a 30 ms buffer, and MMCSS "Pro Audio" thread priority
3.2 WHEN either output starts THEN the system SHALL CONTINUE TO NOT request IAudioClient3 low latency
3.3 WHEN either output plays THEN the system SHALL CONTINUE TO feed it 32-bit float stereo samples at the device's mix sample rate from the mixer, clamped to plus or minus 1
3.4 WHEN devices are chosen, missing, shared between outputs, removed, or retried THEN the system SHALL CONTINUE TO apply the existing device policy and report the existing statuses
