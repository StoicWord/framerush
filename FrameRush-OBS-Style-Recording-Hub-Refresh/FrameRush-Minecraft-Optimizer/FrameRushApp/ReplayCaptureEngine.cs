using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;

namespace FrameRush;

/// <summary>Desktop replay recorder. ddagrab is a lavfi source; Intel Quick Sync is required.</summary>
internal sealed class ReplayCaptureEngine : IDisposable
{
    private readonly string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FrameRush");
    private readonly string bufferDir;
    private readonly string toolsDir;
    private readonly SemaphoreSlim saveGate = new(1, 1);
    private readonly HttpClient http = new() { Timeout = TimeSpan.FromMinutes(8) };
    private Process? recorder;
    private Process? activeMuxer;
    private Process? activeProbe;
    private bool disposed;
    private StringBuilder recorderErrors = new();
    private bool starting;
    private DateTime captureStartedUtc;
    private DateTime lastStartAttemptUtc = DateTime.MinValue;
    private DateTime nextFfmpegDownloadUtc = DateTime.MinValue;
    private const int SegmentCount = 78; // One-second segments; enough for a 60-second replay plus safe boundaries.
    public AudioMixerSettings AudioSettings { get; set; } = new();

    public bool IsRunning { get { try { return recorder is { HasExited: false }; } catch { return false; } } }
    public bool IsHealthy
    {
        get
        {
            if (!IsRunning) return false;
            try
            {
                string? latest = Directory.GetFiles(bufferDir, "segment-*.mkv").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
                return latest != null && DateTime.UtcNow - File.GetLastWriteTimeUtc(latest) < TimeSpan.FromSeconds(4);
            }
            catch { return false; }
        }
    }
    public string Status { get; private set; } = "Waiting for Minecraft / Badlion…";
    public string Encoder { get; private set; } = "Not initialised";
    public string LastError { get; private set; } = "";
    public string Resolution { get; private set; } = "Desktop native resolution";
    public int Fps { get; private set; } = 60;

    public int BufferedSeconds
    {
        get
        {
            try
            {
                return Directory.GetFiles(bufferDir, "segment-*.mkv").Count(f =>
                    new FileInfo(f).Length > 4096 &&
                    DateTime.UtcNow - File.GetLastWriteTimeUtc(f) > TimeSpan.FromMilliseconds(1500));
            }
            catch { return 0; }
        }
    }

    public ReplayCaptureEngine()
    {
        bufferDir = Path.Combine(root, "ReplayBuffer");
        toolsDir = Path.Combine(root, "tools");
    }

    public async Task StartAsync()
    {
        if (disposed) throw new ObjectDisposedException(nameof(ReplayCaptureEngine));
        if (IsRunning || starting) return;
        if (DateTime.UtcNow - lastStartAttemptUtc < TimeSpan.FromSeconds(12))
            throw new InvalidOperationException("Capture retry is cooling down. FrameRush will retry automatically shortly.");

        starting = true;
        lastStartAttemptUtc = DateTime.UtcNow;
        try
        {
            Directory.CreateDirectory(bufferDir);
            if (recorder != null)
            {
                try
                {
                    if (recorder.HasExited)
                    {
                        string previousError = GetRecorderErrors();
                        if (!string.IsNullOrWhiteSpace(previousError))
                        {
                            LastError = Trim(previousError);
                            Status = "Capture stopped unexpectedly • " + LastError;
                        }
                        recorder.Dispose();
                    }
                }
                catch { }
                recorder = null;
            }

            string ffmpeg = await EnsureFfmpegAsync();
            await VerifyCapabilitiesAsync(ffmpeg);
            if (disposed) throw new ObjectDisposedException(nameof(ReplayCaptureEngine));

            string? highModeError = null;
            try
            {
                Resolution = await StartCaptureProcessAsync(ffmpeg, 60, adaptive: false);
                Fps = 60;
                Encoder = "Intel Quick Sync (h264_qsv)";
                Status = "Capture active • Native desktop • Intel Quick Sync • 60 FPS target";
            }
            catch (Exception highError)
            {
                highModeError = highError.Message;
                // One hardware-only lower-load retry. No software encoder fallback is permitted.
                try
                {
                    Resolution = await StartCaptureProcessAsync(ffmpeg, 30, adaptive: true);
                    Fps = 30;
                    Encoder = "Intel Quick Sync (h264_qsv, adaptive)";
                    Status = "Adaptive capture active • 1280x720 • 30 FPS target • 1080p60 startup failed: " + highModeError;
                }
                catch (Exception lowError)
                {
                    throw new InvalidOperationException("Native 60 FPS capture failed: " + highModeError + " Adaptive 720p30 capture also failed: " + lowError.Message);
                }
            }

            captureStartedUtc = DateTime.UtcNow;
            LastError = "";
            if (highModeError == null)
                Status = "Capture active • Desktop Duplication • Intel Quick Sync • 60 FPS target";
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            Status = "Capture unavailable • " + ex.Message;
            Stop();
            throw;
        }
        finally { starting = false; }
    }

    private async Task<string> StartCaptureProcessAsync(string ffmpeg, int fps, bool adaptive)
    {
        foreach (string stale in Directory.GetFiles(bufferDir, "segment-*.mkv"))
        {
            try { File.Delete(stale); } catch { }
        }
        if (recorder != null)
        {
            try { if (!recorder.HasExited) recorder.Kill(true); } catch { }
            try { recorder.Dispose(); } catch { }
            recorder = null;
        }

        string pattern = Path.Combine(bufferDir, "segment-%03d.mkv");
        string filter = adaptive
            ? "hwmap=derive_device=qsv,format=qsv,vpp_qsv=w=1280:h=720"
            : "hwmap=derive_device=qsv,format=qsv";
        var psi = new ProcessStartInfo(ffmpeg)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true
        };
        var args = new List<string>
        {
            "-hide_banner", "-loglevel", "info", "-nostats",
            "-f", "lavfi", "-i", $"ddagrab=framerate={fps}:draw_mouse=1"
        };
        var audioInputs = new List<(int InputIndex, int Volume)>();
        if (AudioSettings.DesktopAudioEnabled)
        {
            // WASAPI loopback captures Windows desktop playback, including Minecraft audio.
            args.AddRange(new[] { "-f", "wasapi", "-loopback", "1", "-i", "default" });
            audioInputs.Add((audioInputs.Count + 1, AudioSettings.DesktopVolume));
        }
        foreach (var mic in AudioSettings.Microphones.Where(m => m.Enabled && !string.IsNullOrWhiteSpace(m.DeviceName)))
        {
            args.AddRange(new[] { "-f", "dshow", "-i", "audio=" + mic.DeviceName });
            audioInputs.Add((audioInputs.Count + 1, mic.Volume));
        }
        args.AddRange(new[] { "-vf", filter, "-c:v", "h264_qsv", "-preset", "veryfast",
            "-global_quality", adaptive ? "25" : "23", "-look_ahead", "0", "-g", fps.ToString() });
        if (audioInputs.Count > 0)
        {
            var graph = new List<string>();
            for (int i = 0; i < audioInputs.Count; i++)
            {
                double gain = Math.Clamp(audioInputs[i].Volume, 0, 100) / 100.0 * Math.Clamp(AudioSettings.MasterVolume, 0, 100) / 100.0;
                graph.Add($"[{audioInputs[i].InputIndex}:a]volume={gain.ToString("0.00", CultureInfo.InvariantCulture)}[a{i}]");
            }
            graph.Add(string.Join("", Enumerable.Range(0, audioInputs.Count).Select(i => $"[a{i}]")) +
                $"amix=inputs={audioInputs.Count}:duration=longest:dropout_transition=2[aout]");
            args.AddRange(new[] { "-filter_complex", string.Join(";", graph), "-map", "0:v:0", "-map", "[aout]", "-c:a", "aac", "-b:a", "192k", "-ar", "48000" });
        }
        else args.Add("-an");
        args.AddRange(new[] { "-f", "segment", "-segment_time", "1", "-segment_wrap", SegmentCount.ToString(),
            "-reset_timestamps", "1", "-segment_format", "matroska", "-y", pattern });
        foreach (string arg in args) psi.ArgumentList.Add(arg);

        recorderErrors = new StringBuilder();
        recorder = new Process { StartInfo = psi, EnableRaisingEvents = true };
        recorder.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
            {
                lock (recorderErrors)
                {
                    recorderErrors.AppendLine(e.Data);
                    if (recorderErrors.Length > 12000) recorderErrors.Remove(0, recorderErrors.Length - 12000);
                }
            }
        };

        try
        {
            recorder.Start();
            recorder.BeginErrorReadLine();
            _ = recorder.StandardOutput.ReadToEndAsync();

            bool producedSegment = false;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                await Task.Delay(750);
                if (!IsRunning) break;
                producedSegment = Directory.GetFiles(bufferDir, "segment-*.mkv").Any(f =>
                {
                    try { return new FileInfo(f).Length > 4096; }
                    catch { return false; }
                });
                if (producedSegment) break;
            }

            if (!IsRunning || !producedSegment)
            {
                string error = GetRecorderErrors();
                throw new InvalidOperationException("FFmpeg did not produce a completed replay segment. " +
                    (string.IsNullOrWhiteSpace(error) ? "No diagnostic text was emitted." : error));
            }

            if (adaptive) return "1280x720 (adaptive)";
            Match match = Regex.Match(GetRecorderErrors(), @"Video:.*?\b(\d{3,5})x(\d{3,5})", RegexOptions.Singleline);
            return match.Success
                ? match.Groups[1].Value + "x" + match.Groups[2].Value
                : "Native desktop (resolution not reported)";
        }
        catch
        {
            try
            {
                if (recorder is { HasExited: false })
                {
                    recorder.Kill(true);
                    recorder.WaitForExit(1500);
                }
            }
            catch { }
            try { recorder?.Dispose(); } catch { }
            recorder = null;
            throw;
        }
    }

    private async Task VerifyCapabilitiesAsync(string ffmpeg)
    {
        string filters = await RunFfmpegProbeAsync(ffmpeg, "-filters");
        if (!filters.Contains("ddagrab", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("This FFmpeg build does not include the ddagrab video source filter. Install a Windows build compiled with Desktop Duplication support. Capture was not started.");

        string encoders = await RunFfmpegProbeAsync(ffmpeg, "-encoders");
        if (!encoders.Contains("h264_qsv", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("This FFmpeg build does not include the h264_qsv encoder. Hardware capture was not started; software encoding is intentionally disabled.");

        // Confirm that Quick Sync can initialise before launching the rolling recorder.
        await RunFfmpegProbeAsync(ffmpeg,
            "-hide_banner -loglevel error -f lavfi -i color=size=64x64:rate=1 -frames:v 1 -c:v h264_qsv -f null -");

        // A listed filter alone is insufficient: prove that Desktop Duplication can capture a frame.
        try
        {
            await RunFfmpegProbeAsync(ffmpeg,
                "-hide_banner -loglevel error -f lavfi -i ddagrab=framerate=1:draw_mouse=0 -frames:v 1 -f null -");
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException("The ddagrab filter exists, but Windows Desktop Duplication could not capture a test frame. Make sure FrameRush is running in the interactive Windows desktop session and the graphics driver supports Desktop Duplication. " + ex.Message);
        }
    }

    private async Task<string> RunFfmpegProbeAsync(string ffmpeg, string arguments)
    {
        var psi = new ProcessStartInfo(ffmpeg)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (string arg in Tokenize(arguments)) psi.ArgumentList.Add(arg);
        using var process = Process.Start(psi) ?? throw new InvalidOperationException("Could not launch FFmpeg capability check.");
        activeProbe = process;
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            try { process.Kill(true); } catch { }
            activeProbe = null;
            throw new InvalidOperationException("FFmpeg capability check timed out.");
        }
        string output = (await stdout) + "\n" + (await stderr);
        activeProbe = null;
        if (process.ExitCode != 0 && !arguments.Contains("-encoders") && !arguments.Contains("-filters"))
            throw new InvalidOperationException("FFmpeg hardware / desktop capture self-test failed. " + Trim(output));
        return output;
    }

    private static IEnumerable<string> Tokenize(string value) =>
        Regex.Matches(value, "(?:\\\"([^\\\"]*)\\\"|\\S+)")
            .Cast<Match>()
            .Select(match => match.Groups[1].Success ? match.Groups[1].Value : match.Value);

    public async Task<string> SaveReplayAsync(int seconds, string destination)
    {
        if (disposed) throw new ObjectDisposedException(nameof(ReplayCaptureEngine));
        if (!IsRunning)
            throw new InvalidOperationException("Replay buffer is not running. Wait for Minecraft detection and capture initialisation.");
        seconds = seconds <= 30 ? 30 : 60;
        await saveGate.WaitAsync();

        string snapshotDir = Path.Combine(bufferDir, "save-" + Guid.NewGuid().ToString("N"));
        string concat = Path.Combine(snapshotDir, "concat.txt");
        try
        {
            Directory.CreateDirectory(destination);
            Directory.CreateDirectory(snapshotDir);

            // Ignore the newest 1.5 seconds, then snapshot the selected files. The recorder can
            // continue rotating its own ring while FFmpeg assembles this private snapshot.
            var candidates = Directory.GetFiles(bufferDir, "segment-*.mkv")
                .Select(path => new FileInfo(path))
                .Where(file => DateTime.UtcNow - file.LastWriteTimeUtc > TimeSpan.FromMilliseconds(1500) && file.Length > 4096)
                .OrderByDescending(file => file.LastWriteTimeUtc)
                .ToList();
            var selected = candidates.Take(seconds + 5).OrderBy(file => file.LastWriteTimeUtc).ToList();
            if (selected.Count < seconds + 1)
                throw new InvalidOperationException($"Replay buffer is warming up ({selected.Count} completed segments available; at least {seconds + 1} are required to guarantee a full {seconds}-second clip). Wait longer and try again.");

            var snapshots = new List<string>();
            foreach (FileInfo item in selected)
            {
                string target = Path.Combine(snapshotDir, Path.GetFileName(item.FullName));
                try
                {
                    long beforeLength = item.Length;
                    DateTime beforeWrite = item.LastWriteTimeUtc;
                    await using (var source = new FileStream(item.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    await using (var targetStream = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        await source.CopyToAsync(targetStream);

                    var after = new FileInfo(item.FullName);
                    if (new FileInfo(target).Length == beforeLength && beforeLength > 4096 &&
                        after.Length == beforeLength && after.LastWriteTimeUtc == beforeWrite)
                        snapshots.Add(target);
                    else
                        File.Delete(target);
                }
                catch (IOException) { try { File.Delete(target); } catch { } }
            }

            if (snapshots.Count < seconds + 1)
                throw new InvalidOperationException($"Only {snapshots.Count} stable segments could be snapshotted; {seconds + 1} are required for a full clip. No clip was written; press the hotkey again in a moment.");

            File.WriteAllLines(concat, snapshots.Select(path => "file '" + path.Replace("'", "'\\''") + "'"));
            string ffmpeg = Path.Combine(toolsDir, "ffmpeg.exe");
            string output = Path.Combine(destination, "fm-replay_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss-fff") + ".mkv");
            var psi = new ProcessStartInfo(ffmpeg)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true
            };
            foreach (string arg in new[] { "-hide_banner", "-loglevel", "error", "-f", "concat", "-safe", "0", "-i", concat, "-t", seconds.ToString(), "-c", "copy", "-y", output })
                psi.ArgumentList.Add(arg);

            if (disposed) throw new ObjectDisposedException(nameof(ReplayCaptureEngine));
            using var muxer = Process.Start(psi) ?? throw new InvalidOperationException("Could not start FFmpeg replay assembler.");
            activeMuxer = muxer;
            Task<string> errorTask = muxer.StandardError.ReadToEndAsync();
            _ = muxer.StandardOutput.ReadToEndAsync();
            await muxer.WaitForExitAsync();
            string error = await errorTask;
            activeMuxer = null;
            if (muxer.ExitCode != 0 || !File.Exists(output) || new FileInfo(output).Length < 4096)
            {
                try { if (File.Exists(output)) File.Delete(output); } catch { }
                throw new InvalidOperationException("Could not assemble replay clip. " + Trim(error));
            }
            return output;
        }
        finally
        {
            activeMuxer = null;
            try { if (Directory.Exists(snapshotDir)) Directory.Delete(snapshotDir, true); } catch { }
            saveGate.Release();
        }
    }

    public async Task<IReadOnlyList<string>> EnumerateMicrophonesAsync()
    {
        string ffmpeg = await EnsureFfmpegAsync();
        var psi = new ProcessStartInfo(ffmpeg)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardError = true, RedirectStandardOutput = true
        };
        foreach (string arg in new[] { "-hide_banner", "-list_devices", "true", "-f", "dshow", "-i", "dummy" }) psi.ArgumentList.Add(arg);
        using var process = Process.Start(psi) ?? throw new InvalidOperationException("Could not enumerate Windows microphone devices.");
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        _ = process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        string output = await stderr;
        var devices = Regex.Matches(output, "\\\"([^\\\"]+)\\\"\\s*\\(audio\\)", RegexOptions.IgnoreCase)
            .Cast<Match>().Select(m => m.Groups[1].Value).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return devices;
    }

    private async Task<string> EnsureFfmpegAsync()
    {
        Directory.CreateDirectory(toolsDir);
        string exe = Path.Combine(toolsDir, "ffmpeg.exe");
        if (File.Exists(exe)) return exe;
        if (DateTime.UtcNow < nextFfmpegDownloadUtc)
            throw new InvalidOperationException("The previous FFmpeg download did not complete. FrameRush will not repeatedly download it; retry is delayed for five minutes.");
        nextFfmpegDownloadUtc = DateTime.UtcNow.AddMinutes(5);

        Status = "Downloading FFmpeg recording tools (one-time setup)…";
        string archive = Path.Combine(toolsDir, "ffmpeg-essentials.zip");
        const string url = "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip";
        using (var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead))
        {
            response.EnsureSuccessStatusCode();
            await using var stream = File.Create(archive);
            await response.Content.CopyToAsync(stream);
        }
        try
        {
            using var zip = ZipFile.OpenRead(archive);
            ZipArchiveEntry? entry = zip.Entries.FirstOrDefault(item => item.FullName.EndsWith("/bin/ffmpeg.exe", StringComparison.OrdinalIgnoreCase));
            if (entry == null) throw new InvalidOperationException("Downloaded FFmpeg package did not contain ffmpeg.exe.");
            entry.ExtractToFile(exe, true);
        }
        finally { try { File.Delete(archive); } catch { } }
        return exe;
    }

    public void Stop(string reason = "Minecraft closed • replay capture stopped")
    {
        try
        {
            if (recorder is { HasExited: false })
            {
                recorder.Kill(true);
                recorder.WaitForExit(2500);
            }
        }
        catch { }
        try { recorder?.Dispose(); } catch { }
        recorder = null;
        if (string.IsNullOrEmpty(LastError)) Status = reason;
    }

    public string GetRecorderErrors()
    {
        lock (recorderErrors) return recorderErrors.ToString();
    }

    private static string Trim(string value) =>
        string.IsNullOrWhiteSpace(value) ? "No FFmpeg diagnostic was returned." : value.Length > 1200 ? value[^1200..] : value;

    public void Dispose()
    {
        disposed = true;
        Stop();
        try
        {
            if (activeMuxer is { HasExited: false })
            {
                activeMuxer.Kill(true);
                activeMuxer.WaitForExit(1500);
            }
        }
        catch { }
        try { activeMuxer?.Dispose(); } catch { }
        activeMuxer = null;
        try
        {
            if (activeProbe is { HasExited: false })
            {
                activeProbe.Kill(true);
                activeProbe.WaitForExit(1500);
            }
        }
        catch { }
        try { activeProbe?.Dispose(); } catch { }
        activeProbe = null;
        http.Dispose();
        // Do not dispose saveGate here: an in-flight save must be able to release it in its finally block.
    }
}
