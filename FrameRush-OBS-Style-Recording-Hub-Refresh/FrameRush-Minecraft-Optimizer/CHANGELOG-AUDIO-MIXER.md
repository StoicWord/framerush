# FrameRush Recording Hub / Audio Mixer update

- Added an OBS-inspired Audio Mixer panel to the existing Recording page.
- Added Windows desktop playback capture through FFmpeg WASAPI loopback. Minecraft/Badlion sound is included in this desktop stream.
- Added multiple microphone sources using FFmpeg DirectShow inputs.
- Microphone sources can be added and removed independently, enabled/disabled, assigned to detected devices, and individually volume-adjusted.
- Added Desktop Audio enable/disable and volume controls plus a master level control.
- Added microphone device enumeration and refresh.
- Persisted audio source selections and levels in the existing `%LOCALAPPDATA%\\FrameRush\\replay-settings.json` settings file.
- Added audio mixing to the rolling MKV segment stream; replay snapshots therefore include the captured audio.
- Explicit limitation: a separate per-process Minecraft/Game Audio fader is not implemented. Standard WASAPI loopback captures the Windows output mix, so Minecraft sound is part of Desktop Audio. The UI states this rather than presenting a fake independent control.

## Validation

Source-level inspection completed. Windows FFmpeg device enumeration, WASAPI loopback, DirectShow microphone capture, audio mixing, and full Windows compilation require a Windows machine with the relevant audio devices and FFmpeg build. They were not executable in this Linux environment; do not treat them as hardware-validated.
