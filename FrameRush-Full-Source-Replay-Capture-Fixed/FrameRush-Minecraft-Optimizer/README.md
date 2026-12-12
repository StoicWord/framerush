# FrameRush — Windows Game Performance Suite

FrameRush is a Windows 11 desktop utility for monitoring a Minecraft Java process and applying conservative, reversible process-priority changes. The interface uses a red/orange FrameRush theme and the standard Windows title bar (native minimise, maximise/restore and close controls).

## Automatic setup and build

1. Extract the ZIP.
2. Double-click `SetupAndRun.bat`.
3. If the local `.tools\dotnet` SDK is missing, the script downloads Microsoft's official .NET 8 SDK into that folder without requiring a machine-wide install.
4. The script publishes a self-contained Windows x64 executable to `publish\FrameRush.exe` and launches it.

The EXE can then be run directly without a separately installed .NET runtime. An internet connection is required for the first SDK download and NuGet restore.

## Pages

- **Hub:** main home page with system snapshot, Minecraft detection and quick navigation.
- **Main:** live overview of CPU, RAM and the selected Minecraft Java process.
- **Game Boost:** inspect Java command lines, select the correct process and apply reversible Above Normal priority.
- **Recording:** replay duration, quality target, F9 hotkey display and save-directory selection UI.
- **Live Preview:** preview surface and explicit inactive state when no capture backend is connected.
- **Clip Library:** lists `fm-replay*.mkv` files from the configured folder and opens selected clips.
- **Media Player:** choose an MKV/video file and open it in the Windows default media player.
- **CPU Optimisation:** view per-process CPU sampling and the safe scheduling action.
- **Memory Optimisation:** inspect physical RAM and Java working set; explains why force-clearing RAM is avoided.
- **Network Optimisation:** one-click Windows DNS cache flush, adapter/DNS information and five-probe ping diagnostics.
- **System Information:** Windows architecture, logical processor count and physical memory.
- **Settings:** restore checkpoint and safety/build information.

## Replay capture status

This source version includes an FFmpeg-backed desktop replay capture engine. When a Minecraft-like Java process is detected, it attempts to capture the Windows desktop at 720p30, encode with Intel Quick Sync (`h264_qsv`), and keep a rolling MKV segment buffer. F9 assembles the previous 30 or 60 seconds into an `fm-replay_` clip.

The capture path uses FFmpeg's `ddagrab` filter through the `lavfi` input and downloads D3D11 frames before scaling. Actual capture still depends on the downloaded FFmpeg build, Windows Desktop Duplication support, graphics driver, and Quick Sync availability. This project has not been validated on every hardware configuration. The Live Preview page remains a placeholder; this revision does not render an embedded live preview or capture audio.

## Network button behaviour

`Flush DNS & refresh network` runs `ipconfig /flushdns` and refreshes the adapter/DNS display. It does not change DNS providers, promise lower Minecraft ping, renew the IP lease, reset Winsock or interrupt the network connection. Winsock resets and adapter resets are intentionally not bundled into a casual one-click action because they can break connectivity and may require a reboot or administrator rights.

## Safety and limitations

- The only game-process modification is setting the selected Java process to **Above Normal** priority.
- The previous priority and process start time are checkpointed; FrameRush restores the setting on exit and attempts recovery on the next launch after an interrupted session.
- No Real-Time priority, process killing, affinity pinning, registry tweaks, service disabling, security changes, forced RAM clearing or power-plan changes.
- A DNS cache flush can fix stale name-resolution entries; it does not reduce the physical route latency to a Minecraft server.
- Higher process priority does not create extra CPU/GPU capacity and cannot fix thermal throttling, GPU limits, server lag or poor JVM configuration.
- Java process command lines are queried through Windows CIM/PowerShell. If command-line metadata is unavailable, select the Java process manually using its PID and memory usage.

Run normally first. Administrator privileges should not be necessary for the normal process-priority and DNS-cache operations.
