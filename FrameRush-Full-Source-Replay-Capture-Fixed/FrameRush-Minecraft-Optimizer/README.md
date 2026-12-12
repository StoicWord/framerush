# FrameRush — Windows Game Performance Suite

FrameRush is a Windows 11 desktop utility for monitoring a Minecraft Java process and applying conservative, reversible process-priority changes. The interface uses a red/orange FrameRush theme and the standard Windows title bar.

## Automatic setup and build

1. Extract the ZIP.
2. Double-click `SetupAndRun.bat`.
3. If the local `.tools\\dotnet` SDK is missing, the script downloads Microsoft's official .NET 8 SDK into that folder.
4. The script publishes a self-contained Windows x64 executable to `publish\\FrameRush.exe`.

The EXE can run without a separately installed .NET runtime. An internet connection is required for the first SDK download and NuGet restore.

## Pages

- **Hub:** system snapshot, Minecraft status and quick navigation.
- **Main:** live overview of CPU, RAM and the selected Minecraft Java process.
- **Game Boost:** inspect Java command lines, select the correct process and apply reversible Above Normal priority.
- **Recording:** replay capture status, replay duration, hotkey and storage.
- **Live Preview:** currently a placeholder; no embedded live preview is implemented in this source version.
- **Clip Library:** lists saved MKV clips.
- **Media Player:** opens a selected video in the Windows default media player.
- **CPU / Memory Optimisation:** process sampling and physical-memory information.
- **Network Optimisation:** DNS cache flush and connection diagnostics.
- **System Information:** Windows architecture, logical processor count and physical memory.
- **Settings:** restore checkpoint and safety information.

## Replay capture and performance

When a Minecraft-like Java process is detected, this source version attempts to capture the Windows desktop at **720p30** and maintain a rolling MKV segment buffer. F9 saves the previous 30 or 60 seconds.

The capture pipeline uses FFmpeg's `ddagrab` Direct3D 11 source and attempts to map frames directly to Intel Quick Sync for hardware scaling and H.264 encoding. This avoids the previous path that downloaded every BGRA frame to system memory and scaled it on the CPU.

The engine deliberately uses a conservative 30 FPS capture target, QSV low-lookahead settings and a one-frame asynchronous depth to reduce contention on integrated graphics. This can reduce recording overhead, but it cannot guarantee zero Minecraft FPS loss. Actual results depend on the Intel graphics driver, GPU load, display mode, FFmpeg build and game settings.

**Compatibility note:** direct D3D11-to-QSV frame mapping depends on the FFmpeg build and Intel driver. If the hardware mapping cannot initialise, capture reports an error rather than silently switching to a CPU-heavy software encoder. This source change has not yet been validated on the target Windows laptop; test it in-game and compare Minecraft FPS and frametime with recording off and on.

The Live Preview page remains a placeholder. This revision does not implement embedded live preview or audio capture.

## Network button behaviour

`Flush DNS & refresh network` runs `ipconfig /flushdns` and refreshes adapter/DNS information. It does not change DNS providers or promise lower game ping.

## Safety and limitations

- The only game-process modification is setting the selected Java process to **Above Normal** priority.
- The previous priority and process start time are checkpointed; FrameRush restores the setting on exit and attempts recovery after an interrupted session.
- No Real-Time priority, process killing, affinity pinning, registry tweaks, service disabling, security changes, forced RAM clearing or power-plan changes.
- Higher process priority does not create extra CPU/GPU capacity and cannot fix thermal throttling, GPU limits, server lag or poor JVM configuration.
- Java process command lines are queried through Windows CIM/PowerShell. If command-line metadata is unavailable, select the Java process manually.
