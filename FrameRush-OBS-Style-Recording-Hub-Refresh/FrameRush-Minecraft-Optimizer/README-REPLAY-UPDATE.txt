FrameRush replay engine update
===============================

- Corrected FFmpeg input syntax: ddagrab is used as a lavfi source (`-f lavfi -i ddagrab=...`), not `-f ddagrab -i desktop`.
- Added runtime capability checks for the ddagrab filter and h264_qsv encoder, plus a Quick Sync encoder initialisation probe.
- Capture uses the native desktop frame size, 60 FPS target, D3D11-to-QSV hardware-frame mapping, H.264 Quick Sync, and MKV rolling segments. If the native 60 FPS path fails during startup, one hardware-only 1280x720/30 FPS QSV VPP attempt is made. There is no software-encoder fallback.
- Rolling buffer uses a bounded 78-segment ring. Saves snapshot completed segment files before concat/remux, validate source stability, and use unique fm-replay_ filenames.
- Added persistent 30/60-second setting, F1-F12 configurable global hotkey (F9 default), and persistent save-directory setting.
- Minecraft scanning now inspects Java command line and executable path and recognises the requested Badlion build markers / Minecraft 1.8.9 client main class. Scanning runs every five seconds while the UI timer remains responsive at its normal interval.
- Added capture retry cooldown, FFmpeg download cooldown, rolling-output health monitoring, recorder cleanup, success-only Windows notification sound, and full saved-path feedback.

Build:
1. Extract the FrameRush-Minecraft-Optimizer folder.
2. Run SetupAndRun.bat. Its local .NET 8 SDK setup remains intact.
3. The script publishes a self-contained Windows x64 EXE into publish\.

Important validation limitation:
The current authoring environment is Linux and has no .NET SDK installed; outbound DNS/network access is unavailable. Therefore the Windows WinForms project could not be compiled here, and actual ddagrab / Intel Quick Sync desktop capture, global hotkey, and Windows sound cannot be exercised here. The bundled Linux FFmpeg is not a valid test of Windows Desktop Duplication or QSV. Do not treat this source update as a verified Windows binary.
