# Sending Tapdeck to other people (voice chat setup)

Tapdeck plays sounds on your speakers or headset by default. To let people in a call, such as Discord, hear the soundboard, you need a virtual audio cable. Tapdeck does not include one. Install [VB-Cable](https://vb-audio.com/Cable/) or another virtual cable first.

## Why a virtual cable is needed

Windows does not send one app's output straight into another app's microphone input. Discord, OBS, and games only record from input devices. A virtual cable is a pair of devices that connects them:

- **CABLE Input** receives audio. Tapdeck plays into it.
- **CABLE Output** provides the same audio as a microphone. Discord records from it.

Discord only accepts one input device at a time. So your real microphone and the soundboard have to share one device. The cable is that shared device.

## Setup

Do these steps once, after installing VB-Cable and restarting Windows if the installer asks.

### 1. Tapdeck

Open Tapdeck's settings and set the **Cable** dropdown to **CABLE Input**.

Set **Monitor** to your headset or speakers if you want to hear the soundboard yourself.

### 2. Route your microphone into the cable

Windows can copy your microphone into CABLE Input. Without this step, people hear the soundboard but not you.

1. Open **Sound settings > More sound settings > Recording**.
2. Right-click your **microphone** (not CABLE Output) and choose **Properties**.
3. Open the **Listen** tab.
4. Check **Listen to this device**.
5. Under **Playback through this device**, choose **CABLE Input**.
6. Click **Apply**.

This setting does not play your voice back to you. It only sends your microphone into the cable. Choosing your headset here would make you hear yourself with a delay, so keep it on CABLE Input.

### 3. Discord

Open **Settings > Voice & Video** and set **Input Device** to **CABLE Output**.

Your voice goes through CABLE Input (step 2), and the soundboard goes through CABLE Input (step 1). Discord receives both from CABLE Output.

## Check that it works

1. Open **Sound settings > More sound settings > Recording**.
2. Speak into your microphone. The level bar on your microphone should move.
3. Look at **CABLE Output**. Its level bar should also move when you speak.
4. Play a sound in Tapdeck. The CABLE Output bar should move.
5. In Discord, use the microphone test in Voice & Video settings, or ask a friend to join and listen.

If step 3 does not move but step 2 does, the microphone route in step 2 is not active. Check that **Listen to this device** is still checked after you click Apply, and that the microphone is not muted.

## Notes

- Your Windows microphone and speakers still work normally. Only the apps you set to CABLE Output hear the cable.
- If you use a different voice app, set its input to CABLE Output the same way as Discord.
- Setup names can differ slightly between Windows versions and VB-Cable releases.
