# Audio Mixer

Open **Recording** in FrameRush and use **Recording Hub • Audio Mixer**.

- **Desktop Audio** captures the Windows playback mix using FFmpeg WASAPI loopback. Minecraft/Badlion audio is included in this mix.
- **+ Add microphone** enumerates FFmpeg DirectShow audio inputs and adds another independently configurable microphone source.
- Each microphone can be enabled/disabled, assigned to a detected input device, volume-adjusted, or removed.
- **Master** applies an overall level to the active audio sources.
- Settings are saved alongside the existing replay settings and are applied to the rolling MKV capture.

Important: a separate Minecraft-only audio fader is not available in this update. Standard WASAPI loopback records the Windows output mix, not a single process. FrameRush deliberately does not pretend that Desktop Audio and Game Audio are independent sources.

If audio capture fails, check Windows microphone privacy permissions, the selected DirectShow device name, and whether the installed FFmpeg build exposes `wasapi` and `dshow` input devices.
