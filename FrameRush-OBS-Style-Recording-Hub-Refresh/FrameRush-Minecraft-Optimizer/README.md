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
- **Recording:** live capture status, 30/60-second replay duration, configurable global hotkey, encoder diagnostics and save-directory selection.
- **Live Preview:** preview surface and explicit inactive state when no capture backend is connected.
- **Clip Library:** lists `fm-replay*.mkv` files from the configured folder and opens selected clips.
- **Media Player:** choose an MKV/video file and open it in the Windows default media player.
- **CPU Optimisation:** view per-process CPU sampling and the safe scheduling action.
- **Memory Optimisation:** inspect physical RAM and Java working set; explains why force-clearing RAM is avoided.
- **Network Optimisation:** one-click Windows DNS cache flush, adapter/DNS information and five-probe ping diagnostics.
- **System Information:** Windows architecture, logical processor count and physical memory.
- **Settings:** restore checkpoint and safety/build information.

## Replay capture

- Capture source is FFmpeg's `ddagrab` **lavfi video source** (`-f lavfi -i "ddagrab=framerate=60:draw_mouse=1"`), not an input demuxer.
- Before capture, FrameRush checks for the `ddagrab` filter and `h264_qsv` encoder, then runs a short Quick Sync encoder initialisation probe. Capture does not silently fall back to CPU encoding.
- Captures the Windows desktop while a positively identified Minecraft/Badlion Java process is running; this is not an isolated game-window hook. The primary path uses native desktop dimensions and a 60 FPS target without a forced scaling pass. If that path fails during initialisation, FrameRush makes one hardware-only Quick Sync VPP attempt at 1280x720 / 30 FPS; it never falls back to CPU encoding.
- One-second MKV segments are held in a bounded rolling set. On save, completed segments are copied to a private snapshot before concat/remux so rotation cannot overwrite files being assembled. The recorder's segment timestamps are monitored for stalls, and capture is restarted after a cooldown. Replay output uses `fm-replay_*.mkv`.
- F9 is the default global hotkey. F1–F12 can be selected on the Recording page. Replay duration is 30 or 60 seconds and the output directory is configurable.
- A Windows notification sound is played only after the completed MKV passes the output checks.
- Game audio and an embedded live preview are not implemented. The notification sound is not part of the recording.
- FFmpeg capture and Quick Sync support depend on the installed FFmpeg build, Intel driver, Windows desktop session, and GPU load. 1080p60 is a target, not a guarantee; no zero-FPS-impact claim is made.

## Build / verification notes

The project targets .NET 8 WinForms for Windows x64. `SetupAndRun.bat` retains its local .NET SDK bootstrap. Building and actual Desktop Duplication capture require Windows. The source package can be inspected on other operating systems, but Linux cannot validate Windows Desktop Duplication, Intel Quick Sync, global Windows hotkeys, or the Windows notification sound.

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
