# FrameRush Recording Hub UI refresh

## Updated
- Reworked the Recording page into an OBS-inspired multi-dock workspace with a capture-profile dock, honest preview panel, audio mixer dock, source summary, replay controls, and engine diagnostics.
- Restyled microphone channels into compact mixer strips with enable/disable, device selection, per-input gain, and remove controls.
- Added a dedicated master output slider and desktop loopback channel styling.
- Kept replay hotkey, replay duration, save action, engine status, encoder/resolution reporting, and settings persistence connected to the existing implementation.
- Kept the preview explicitly marked unavailable; no fake live preview or simulated audio meters are displayed.
- Kept the current audio limitation visible: Minecraft audio is included in desktop loopback; separate per-process game audio is not yet implemented.

## Validation
- Source brace-balance check passed.
- ZIP integrity checked after packaging.
- Windows/.NET compilation and runtime UI validation were not available in this environment. Build on Windows with the existing `SetupAndRun.bat` before treating this UI refresh as runtime-verified.
