FrameRush full source package
=============================

This is the complete project source, not an incremental patch.

Build:
1. Extract the FrameRush-Minecraft-Optimizer folder.
2. Run SetupAndRun.bat from that folder.
3. The script installs the local .NET 8 SDK if required and publishes the Windows x64 app.

Replay:
- F9 requests a replay save.
- Choose 30 or 60 seconds in the Recording page.
- MKV clips use the fm-replay_ filename prefix.
- FFmpeg is downloaded to %LOCALAPPDATA%\FrameRush\tools on first capture.
- Desktop capture targets 720p30 using FFmpeg ddagrab + Intel Quick Sync.
- ddagrab is opened as a lavfi source; D3D11 frames are downloaded before scaling.

Important:
- Capture records the desktop while a Minecraft-like Java process is detected; it is not isolated game-window capture.
- Intel Quick Sync / ddagrab support depends on the FFmpeg build and graphics driver.
- Audio capture and embedded live preview are not implemented in this source revision.
- No zero-FPS-impact guarantee is possible.
- Windows compilation and actual capture must be tested on the target PC.
