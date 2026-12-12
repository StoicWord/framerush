# FrameRush replay engine changelog

## Replay engine update

- Corrected the FFmpeg source invocation: `ddagrab` is now opened through `-f lavfi -i ddagrab=...`; the old `-f ddagrab -i desktop` invocation is removed.
- Added FFmpeg capability checks for `ddagrab` and `h264_qsv`, an actual QSV initialisation probe, and a one-frame Desktop Duplication probe.
- Added startup validation that waits for a completed segment before displaying capture as active.
- Added a 60 FPS native-desktop Quick Sync path and one hardware-only adaptive retry at 1280x720 / 30 FPS if the primary path fails during startup. No software encoder fallback is used.
- Added a 78-slot one-second MKV rolling buffer, stable-file snapshots, ring-rotation safety checks, and concat/remux assembly for 30- and 60-second clips.
- Added exact-duration output trimming and unique `fm-replay_` filenames.
- Added persistent replay duration, configurable F1-F12 global hotkey (F9 default), and persistent output directory.
- Added five-second Java process scans using command-line and executable-path metadata, with Badlion build and Minecraft 1.8.9 client markers.
- Added automatic capture retry cooldown, FFmpeg download retry cooldown, rolling-output health monitoring, and recorder cleanup.
- Added success-only Windows notification sound and saved-file path feedback.
- Preserved existing FrameRush pages, branding, optimisation features, and local .NET SDK bootstrap.

## Recording Hub / Audio Mixer follow-up

See `CHANGELOG-AUDIO-MIXER.md` and `README-AUDIO-MIXER.md` for the OBS-inspired mixer update, multiple DirectShow microphone inputs, WASAPI desktop loopback, per-source gain controls, and the explicit limitation around separate per-process Minecraft audio.
