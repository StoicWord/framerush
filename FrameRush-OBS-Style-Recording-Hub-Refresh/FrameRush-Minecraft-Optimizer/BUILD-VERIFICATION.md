# Build and test verification

## Environment limitation

This update was prepared in a Linux environment. No .NET SDK, C# compiler, or Windows runtime was installed, and outbound DNS/network access was unavailable. Consequently:

- The Windows WinForms project was **not compiled** here.
- No standalone Windows x64 EXE was produced.
- Actual Windows Desktop Duplication (`ddagrab`), Intel Quick Sync capture, global hotkey registration, Windows notification sound, and Windows CIM process metadata were **not testable** here.

Run `SetupAndRun.bat` on Windows to perform the real .NET 8 SDK bootstrap and publish the Windows x64 EXE.

## Tests performed

| Test | Result | Scope |
|---|---|---|
| Inspect original source ZIP | Passed | Found the existing WinForms project, replay engine, project file, and setup/build scripts. |
| Confirm old FFmpeg syntax | Passed | Found the incorrect `-f ddagrab -i desktop` input invocation. |
| Local FFmpeg filter capability check | Expected limitation | Local Debian FFmpeg 7.1.5 did not contain `ddagrab`. |
| Local FFmpeg encoder listing | Partial | `h264_qsv` was listed, but this Linux environment could not initialise a Media SDK session (`MFX session: -9`). This is not a Windows/Intel test. |
| Segment ring rotation simulation | Passed | A 90-second synthetic test source with a 78-slot segment ring retained exactly 78 segment files. |
| 30-second clip assembly simulation | Passed | FFmpeg concat/remux output reported exactly 30.000 seconds. |
| 60-second clip assembly simulation | Passed | FFmpeg concat/remux output reported exactly 60.000 seconds. |
| Minecraft process matching logic | Limited | Equivalent test cases recognised the supplied Badlion build / 1.8.9 client markers and rejected unrelated Java and Minecraft server command lines. The Windows CIM integration itself was not run. |

## Not verified

- C# compilation and Windows x64 publishing.
- Live 1080p60 performance, frame pacing, GPU load, and FPS impact on the target PC.
- D3D11-to-QSV hardware-frame mapping and the adaptive QSV VPP path on Intel Iris Xe.
- Actual replay save through the WinForms F9 handler, hotkey conflict handling, Windows sound, and cleanup under Windows process termination.

Do not treat this package as a tested Windows executable until it has been built and exercised on the target Windows machine.

## Audio mixer follow-up validation

- Source-level mixer UI/settings smoke test: passed.
- Audio input index and `amix` graph construction smoke test (desktop + three microphones): passed.
- C# brace/delimiter count sanity check: passed (not a substitute for compilation).
- Windows .NET compilation: not run; this environment has no `dotnet` executable.
- Windows WASAPI loopback, DirectShow microphone enumeration/capture, and physical audio-level validation: not run; requires Windows and actual audio devices.
- Separate per-process Minecraft audio isolation: not implemented in this update. Minecraft sound is captured as part of the Windows Desktop Audio loopback mix.
