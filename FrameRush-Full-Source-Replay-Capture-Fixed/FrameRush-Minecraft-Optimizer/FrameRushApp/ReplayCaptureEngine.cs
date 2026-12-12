using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;

namespace FrameRush;

internal sealed class ReplayCaptureEngine : IDisposable
{
    private readonly string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FrameRush");
    private readonly string bufferDir;
    private readonly string toolsDir;
    private Process? recorder;
    private readonly HttpClient http = new() { Timeout = TimeSpan.FromMinutes(8) };
    private bool starting;
    public bool IsRunning => recorder is { HasExited: false };
    public string Status { get; private set; } = "Waiting for Minecraft / Badlion…";

    public ReplayCaptureEngine()
    {
        bufferDir = Path.Combine(root, "ReplayBuffer");
        toolsDir = Path.Combine(root, "tools");
    }

    public async Task StartAsync()
    {
        if (IsRunning || starting) return;
        starting = true;
        try
        {
            Directory.CreateDirectory(bufferDir);
            string ffmpeg = await EnsureFfmpegAsync();
            // Prefer Desktop Duplication + Intel Quick Sync. No software encoder fallback:
            // that could overwhelm low-power laptop CPUs.
            // ddagrab is an FFmpeg video filter source, not an input device.
            // It produces D3D11 hardware frames; download them before using the
            // software scaler, then pass NV12 frames to the Quick Sync encoder.
            // Keep capture at 720p30 to limit load on integrated graphics.
            string args = "-hide_banner -loglevel error -nostats -f lavfi -i \"ddagrab=framerate=30:draw_mouse=1\" " +
                          "-vf \"hwdownload,format=bgra,scale=1280:-2:flags=fast_bilinear,format=nv12\" " +
                          "-an -c:v h264_qsv -global_quality 27 -look_ahead 0 -g 30 " +
                          "-f segment -segment_time 1 -segment_wrap 90 -reset_timestamps 1 -segment_format matroska " +
                          "-strftime 0 \"" + Path.Combine(bufferDir, "segment-%03d.mkv") + "\"";
            recorder = new Process
            {
                StartInfo = new ProcessStartInfo(ffmpeg, args)
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardError = true, RedirectStandardOutput = true
                },
                EnableRaisingEvents = true
            };
            recorder.Start();
            await Task.Delay(1800);
            if (recorder.HasExited)
            {
                string err = await recorder.StandardError.ReadToEndAsync();
                recorder.Dispose(); recorder = null;
                throw new InvalidOperationException("FFmpeg could not start Desktop Duplication / Intel Quick Sync. " + Trim(err));
            }
            Status = "Replay buffer active • 720p30 target • Intel Quick Sync • Press F9 to save";
        }
        finally { starting = false; }
    }

    public async Task<string> SaveReplayAsync(int seconds, string destination)
    {
        if (!IsRunning) throw new InvalidOperationException("Replay buffer is not running. Start Minecraft and wait for capture to initialise.");
        seconds = seconds <= 30 ? 30 : 60;
        Directory.CreateDirectory(destination);
        // Avoid the newest segment because FFmpeg may still be writing it.
        var files = Directory.GetFiles(bufferDir, "segment-*.mkv")
            .Select(f => new FileInfo(f)).Where(f => DateTime.UtcNow - f.LastWriteTimeUtc > TimeSpan.FromMilliseconds(900))
            .OrderByDescending(f => f.LastWriteTimeUtc).Take(seconds + 2).OrderBy(f => f.LastWriteTimeUtc).ToList();
        if (files.Count < Math.Min(10, seconds / 2))
            throw new InvalidOperationException("Replay buffer is still warming up. Wait a few seconds and press F9 again.");

        string ffmpeg = Path.Combine(toolsDir, "ffmpeg.exe");
        string stamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
        string output = Path.Combine(destination, "fm-replay_" + stamp + ".mkv");
        string concat = Path.Combine(bufferDir, "concat-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            // FFmpeg concat demuxer expects single-quoted paths with embedded quote escaping.
            File.WriteAllLines(concat, files.Select(f => "file '" + f.FullName.Replace("'", "'\\''") + "'"));
            var psi = new ProcessStartInfo(ffmpeg) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
            foreach (var a in new[] { "-hide_banner", "-loglevel", "error", "-f", "concat", "-safe", "0", "-i", concat, "-c", "copy", "-y", output }) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi) ?? throw new InvalidOperationException("Could not start FFmpeg clip muxer.");
            string error = await p.StandardError.ReadToEndAsync();
            await p.WaitForExitAsync();
            if (p.ExitCode != 0 || !File.Exists(output) || new FileInfo(output).Length < 4096)
                throw new InvalidOperationException("Could not assemble replay clip. " + Trim(error));
            return "Saved " + Path.GetFileName(output);
        }
        finally { try { File.Delete(concat); } catch { } }
    }

    public void Stop()
    {
        try { if (recorder is { HasExited: false }) { recorder.Kill(true); recorder.WaitForExit(1500); } } catch { }
        recorder?.Dispose(); recorder = null;
        Status = "Minecraft closed • replay capture stopped";
    }

    private async Task<string> EnsureFfmpegAsync()
    {
        Directory.CreateDirectory(toolsDir);
        string exe = Path.Combine(toolsDir, "ffmpeg.exe");
        if (File.Exists(exe)) return exe;
        Status = "Downloading FFmpeg recording tools (one-time setup)…";
        string archive = Path.Combine(toolsDir, "ffmpeg-essentials.zip");
        const string url = "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip";
        using (var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead))
        {
            response.EnsureSuccessStatusCode();
            await using var fs = File.Create(archive);
            await response.Content.CopyToAsync(fs);
        }
        using (var zip = ZipFile.OpenRead(archive))
        {
            var entry = zip.Entries.FirstOrDefault(e => e.FullName.EndsWith("/bin/ffmpeg.exe", StringComparison.OrdinalIgnoreCase));
            if (entry == null) throw new InvalidOperationException("Downloaded FFmpeg package did not contain ffmpeg.exe.");
            entry.ExtractToFile(exe, true);
        }
        try { File.Delete(archive); } catch { }
        return exe;
    }

    private static string Trim(string value) => string.IsNullOrWhiteSpace(value) ? "No FFmpeg diagnostic was returned." : value.Length > 900 ? value[^900..] : value;
    public void Dispose() { Stop(); http.Dispose(); }
}
