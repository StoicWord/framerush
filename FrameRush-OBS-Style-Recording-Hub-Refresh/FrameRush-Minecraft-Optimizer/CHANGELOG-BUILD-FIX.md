# FrameRush build fix

## Fixed
- Corrected the audio mixer filter-graph loop in `FrameRushApp/ReplayCaptureEngine.cs` by adding the missing braces around the loop body. The `gain` declaration and `graph.Add(...)` call now execute inside the `for` loop, fixing CS1023 and the follow-on CS0103 errors for `i` and `gain`.

## Validation
- Confirmed the reported source lines and patched the exact missing block scope.
- ZIP integrity checked after packaging.
- A .NET build could not be run in this environment because the .NET SDK is not installed here. Run `SetupAndRun.bat` on Windows to verify the full application build.
