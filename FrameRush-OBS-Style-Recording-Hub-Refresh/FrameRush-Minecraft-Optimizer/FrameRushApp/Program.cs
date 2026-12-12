using System.Diagnostics;
using System.IO.Compression;
using System.Drawing;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Media;
using System.Windows.Forms;

namespace FrameRush;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}

internal sealed class ProcessBackup
{
    public int Pid { get; set; }
    public long StartTimeUtcTicks { get; set; }
    public ProcessPriorityClass PreviousPriority { get; set; }
}

internal sealed class MainForm : Form
{
    private static readonly Color Bg = Color.FromArgb(17, 18, 22);
    private static readonly Color SidebarBg = Color.FromArgb(22, 23, 28);
    private static readonly Color PanelBg = Color.FromArgb(29, 30, 36);
    private static readonly Color PanelAlt = Color.FromArgb(36, 37, 44);
    private static readonly Color Accent = Color.FromArgb(255, 91, 42);
    private static readonly Color Accent2 = Color.FromArgb(255, 145, 55);
    private static readonly Color TextMain = Color.FromArgb(244, 244, 246);
    private static readonly Color TextMuted = Color.FromArgb(164, 166, 174);

    private readonly TableLayoutPanel shell = new() { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
    private readonly Panel sidebar = new() { Dock = DockStyle.Fill, BackColor = SidebarBg };
    private readonly Panel content = new() { Dock = DockStyle.Fill, BackColor = Bg, Padding = new Padding(28, 22, 28, 24), AutoScroll = false };
    private readonly TableLayoutPanel contentLayout = new() { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Bg, Margin = Padding.Empty };
    private readonly FlowLayoutPanel nav = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = false, Padding = new Padding(12, 22, 12, 0), BackColor = SidebarBg };
    private readonly Label pageTitle = new() { AutoSize = true, Font = new Font("Segoe UI", 22, FontStyle.Bold), ForeColor = TextMain };
    private readonly Label pageSubtitle = new() { AutoSize = true, Font = new Font("Segoe UI", 9.5f), ForeColor = TextMuted };
    private readonly Panel pageHost = new() { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Bg, Padding = new Padding(0, 18, 8, 12) };
    private readonly System.Windows.Forms.Timer monitorTimer = new() { Interval = 1500 };
    private readonly Dictionary<int, ProcessBackup> backups = new();
    private readonly Dictionary<int, (TimeSpan Cpu, DateTime Time)> cpuSamples = new();
    private readonly string backupFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FrameRush", "priority-backups.json");

    private readonly ListView processList = new() { View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false, BorderStyle = BorderStyle.None, BackColor = PanelBg, ForeColor = TextMain, Dock = DockStyle.None };
    private readonly Label gameStatus = new() { AutoSize = true, ForeColor = TextMuted };
    private readonly Label gameMetrics = new() { AutoSize = true, ForeColor = TextMuted };
    private readonly Label overviewCpu = new() { AutoSize = true, ForeColor = TextMain };
    private readonly Label overviewRam = new() { AutoSize = true, ForeColor = TextMain };
    private readonly Label overviewGame = new() { AutoSize = true, ForeColor = TextMain };
    private readonly Label cpuReadout = new() { AutoSize = true, ForeColor = TextMain };
    private readonly Label memoryReadout = new() { AutoSize = true, ForeColor = TextMain };
    private readonly Label systemReadout = new() { AutoSize = true, ForeColor = TextMuted };
    private readonly Label networkReadout = new() { AutoSize = true, ForeColor = TextMuted };
    private readonly TextBox hostInput = new() { Text = "mc.hypixel.net", Width = 260, BackColor = PanelAlt, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle };
    private readonly Label networkStatus = new() { AutoSize = true, ForeColor = TextMuted };
    private readonly Label settingsStatus = new() { AutoSize = true, ForeColor = TextMuted };
    private readonly Button restoreButton = new() { Text = "Restore changed settings", AutoSize = true, Enabled = false };
    private readonly Button boostButton = new() { Text = "Apply safe game boost", AutoSize = true };
    private readonly Button refreshButton = new() { Text = "Refresh Java processes", AutoSize = true };
    private readonly Dictionary<string, Button> navButtons = new();
    private string currentPage = "Overview";
    private int selectedPid;
    private readonly ReplayCaptureEngine replayEngine = new();
    private Label? replayStatusLabel;
    private int replayDurationSeconds = 60;
    private bool replayStartPending;
    private DateTime nextProcessScanUtc = DateTime.MinValue;
    private DateTime nextCaptureRetryUtc = DateTime.MinValue;
    private Keys replayHotkey = Keys.F9;
    private Label? replayDetailsLabel;
    private Label? replayMinecraftLabel;
    private Label? replayLastSavedLabel;
    private string lastSavedReplay = "None";
    private string lastReplayError = "";
    private bool hotkeyRegistered;
    private readonly AudioMixerSettings audioMixerSettings = new();
    private FlowLayoutPanel? microphoneRows;
    private Label? audioDeviceStatus;

    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MemoryStatusEx
    {
        public uint Length; public uint MemoryLoad; public ulong TotalPhys; public ulong AvailPhys; public ulong TotalPageFile; public ulong AvailPageFile; public ulong TotalVirtual; public ulong AvailVirtual; public ulong AvailExtendedVirtual;
    }

    public MainForm()
    {
        Text = "FrameRush | Windows Game Optimizer";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(1040, 700);
        Size = new Size(1320, 850);
        FormBorderStyle = FormBorderStyle.Sizable; // Keep native Windows minimize/maximize/close buttons.
        MaximizeBox = true; MinimizeBox = true;
        BackColor = Bg; ForeColor = TextMain; Font = new Font("Segoe UI", 9.5f);

        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 224));
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        shell.Controls.Add(sidebar, 0, 0); shell.Controls.Add(content, 1, 0);
        Controls.Add(shell);

        BuildSidebar();
        var header = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, RowCount = 2, BackColor = Bg, Margin = Padding.Empty, Padding = new Padding(0, 0, 0, 16) };
        header.Controls.Add(pageTitle, 0, 0); header.Controls.Add(pageSubtitle, 0, 1);
        contentLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        contentLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        contentLayout.Controls.Add(header, 0, 0);
        contentLayout.Controls.Add(pageHost, 0, 1);
        pageHost.Dock = DockStyle.Fill; pageHost.AutoSize = false; pageHost.AutoScroll = true;
        content.Controls.Add(contentLayout);

        processList.Columns.Add("Java / Minecraft process", 370);
        processList.Columns.Add("PID", 82);
        processList.Columns.Add("RAM", 105);
        processList.Columns.Add("CPU", 90);
        processList.Columns.Add("Priority", 125);
        processList.Dock = DockStyle.None; processList.Height = 170;
        processList.FullRowSelect = true;
        processList.SelectedIndexChanged += (_, _) => UpdateSelectedMetrics();

        refreshButton.Click += (_, _) => RefreshJavaProcesses();
        boostButton.Click += (_, _) => ApplyGameBoost();
        restoreButton.Click += (_, _) => RestoreAll();
        monitorTimer.Tick += (_, _) => UpdateLiveMetrics();

        RestoreInterruptedChanges();
        RefreshJavaProcesses();
        Navigate("Hub");
        monitorTimer.Start();
        content.SizeChanged += (_, _) => ResizePageContent();
        pageHost.SizeChanged += (_, _) => ResizePageContent();
        LoadReplaySettings();
        replayEngine.AudioSettings = audioMixerSettings;
        HandleCreated += (_, _) => RegisterReplayHotkey();
        HandleDestroyed += (_, _) => UnregisterReplayHotkey();
        FormClosing += (_, _) => { monitorTimer.Stop(); replayEngine.Dispose(); RestoreAll(false); };
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    protected override void WndProc(ref Message m)
    {
        const int WM_HOTKEY = 0x0312;
        if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == 0xF909)
            _ = SaveReplayFromHotkeyAsync();
        base.WndProc(ref m);
    }

    private async Task SaveReplayFromHotkeyAsync()
    {
        try
        {
            string result = await replayEngine.SaveReplayAsync(replayDurationSeconds, ReplayDirectory);
            lastSavedReplay = result;
            lastReplayError = "";
            SystemSounds.Asterisk.Play();
            if (!IsDisposed && IsHandleCreated)
                BeginInvoke(() => { if (replayStatusLabel != null) replayStatusLabel.Text = "Saved: " + result; if (replayLastSavedLabel != null) replayLastSavedLabel.Text = "Last saved: " + result; });
        }
        catch (Exception ex)
        {
            lastReplayError = "Replay save failed: " + ex.Message;
            if (!IsDisposed && IsHandleCreated)
                BeginInvoke(() => { if (replayStatusLabel != null) replayStatusLabel.Text = lastReplayError; });
        }
    }

    private void BuildSidebar()
    {
        var brand = new Panel { Dock = DockStyle.Top, Height = 112, BackColor = SidebarBg, Padding = new Padding(20, 22, 12, 8) };
        brand.Controls.Add(new Label { Text = "FRAMERUSH", AutoSize = true, ForeColor = Accent, Font = new Font("Segoe UI", 19, FontStyle.Bold), Location = new Point(18, 18) });
        brand.Controls.Add(new Label { Text = "GAME PERFORMANCE SUITE", AutoSize = true, ForeColor = TextMuted, Font = new Font("Segoe UI", 7.5f, FontStyle.Bold), Location = new Point(21, 53) });
        sidebar.Controls.Add(nav); sidebar.Controls.Add(brand);
        brand.BringToFront();
        foreach (var item in new[] { "Hub", "Main", "Game Boost", "Recording", "Live Preview", "Clip Library", "Media Player", "CPU Optimisation", "Memory Optimisation", "Network Optimisation", "System Information", "Settings" })
        {
            var b = new Button { Text = "   " + item, Width = 196, Height = 46, TextAlign = ContentAlignment.MiddleLeft, FlatStyle = FlatStyle.Flat, BackColor = SidebarBg, ForeColor = TextMuted, Font = new Font("Segoe UI", 9.5f), Margin = new Padding(0, 0, 0, 5), Cursor = Cursors.Hand };
            b.FlatAppearance.BorderSize = 0; b.FlatAppearance.MouseOverBackColor = PanelAlt;
            b.Click += (_, _) => Navigate(item);
            nav.Controls.Add(b); navButtons[item] = b;
        }
        var footer = new Label { Text = "FRAME RUSH  •  WINDOWS", Dock = DockStyle.Bottom, Height = 38, TextAlign = ContentAlignment.MiddleCenter, ForeColor = TextMuted, Font = new Font("Segoe UI", 7.5f, FontStyle.Bold) };
        sidebar.Controls.Add(footer);
    }

    private void Navigate(string page)
    {
        currentPage = page;
        foreach (var pair in navButtons) { pair.Value.BackColor = pair.Key == page ? Color.FromArgb(75, 38, 29) : SidebarBg; pair.Value.ForeColor = pair.Key == page ? Accent2 : TextMuted; }
        pageTitle.Text = page;
        pageSubtitle.Text = page switch
        {
             "Hub" => "Your FrameRush home: Minecraft status, system health and quick actions.",
            "Main" => "Live snapshot of your PC and detected Minecraft session.",
            "Recording" => "Configure replay capture, quality, hotkey and storage.",
            "Live Preview" => "Preview the active capture when the replay engine is running.",
            "Clip Library" => "Browse and play your saved FrameRush replays.",
            "Media Player" => "Open a saved replay in your Windows default media player.",
            "Game Boost" => "Select the actual Minecraft Java process and apply reversible scheduling changes.",
            "CPU Optimisation" => "Measure CPU load and apply only safe, reversible game scheduling changes.",
            "Memory Optimisation" => "Understand Java memory use without force-clearing RAM or changing heap limits blindly.",
            "Network Optimisation" => "Run DNS maintenance and connection diagnostics without promising lower game ping.",
            "System Information" => "Hardware and Windows information detected from this PC.",
            _ => "Configure FrameRush behaviour and review what each optimisation changes."
        };
        pageHost.Controls.Clear();
        switch (page)
        {
            case "Hub": BuildHub(); break;
            case "Main": BuildOverview(); break;
            case "Recording": BuildRecordingPage(); break;
            case "Live Preview": BuildPreviewPage(); break;
            case "Clip Library": BuildClipLibraryPage(); break;
            case "Media Player": BuildMediaPlayerPage(); break;
            case "Game Boost": BuildGameBoost(); break;
            case "CPU Optimisation": BuildCpuPage(); break;
            case "Memory Optimisation": BuildMemoryPage(); break;
            case "Network Optimisation": BuildNetworkPage(); break;
            case "System Information": BuildSystemPage(); break;
            default: BuildSettingsPage(); break;
        }
        ResizePageContent();
    }

    private FlowLayoutPanel PageFlow()
    {
        return new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            AutoScroll = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Bg,
            Padding = new Padding(0, 2, 10, 18),
            Margin = Padding.Empty
        };
    }

    private Panel Card(string title, string description, int height = 150, int? width = null)
    {
        int w = width ?? Math.Max(360, pageHost.ClientSize.Width - 44);
        var p = new Panel
        {
            Width = w, Height = height, BackColor = PanelBg,
            Padding = new Padding(20), Margin = new Padding(0, 0, 0, 14)
        };
        p.Controls.Add(new Label { Text = title, AutoSize = true, ForeColor = TextMain, Font = new Font("Segoe UI", 12, FontStyle.Bold), Location = new Point(20, 16) });
        p.Controls.Add(new Label { Text = description, AutoSize = true, ForeColor = TextMuted, Font = new Font("Segoe UI", 8.5f), Location = new Point(21, 43), MaximumSize = new Size(Math.Max(260, w - 45), 0) });
        return p;
    }

    private Label AddText(Panel p, string text, int x, int y, int maxWidth = 0, bool strong = false)
    {
        var l = new Label { Text = text, AutoSize = true, ForeColor = TextMuted, Font = new Font("Segoe UI", 9, strong ? FontStyle.Bold : FontStyle.Regular), Location = new Point(x, y) };
        if (maxWidth > 0) l.MaximumSize = new Size(maxWidth, 0);
        p.Controls.Add(l); return l;
    }

    private Button MakeButton(string text, bool primary = false)
    {
        var b = new Button { Text = text, AutoSize = true, Height = 36, Padding = new Padding(14, 3, 14, 3), FlatStyle = FlatStyle.Flat, BackColor = primary ? Color.FromArgb(174, 61, 31) : PanelAlt, ForeColor = TextMain, Font = new Font("Segoe UI", 9, FontStyle.Bold), Cursor = Cursors.Hand, Margin = new Padding(0, 0, 10, 0) };
        b.FlatAppearance.BorderColor = primary ? Accent : Color.FromArgb(65, 66, 74); b.FlatAppearance.BorderSize = 1;
        return b;
    }

    private void ResizePageContent()
    {
        if (pageHost.IsDisposed || pageHost.ClientSize.Width <= 0) return;
        int width = Math.Max(360, pageHost.ClientSize.Width - 42);
        foreach (Control root in pageHost.Controls)
        {
            if (root is FlowLayoutPanel flow)
            {
                flow.Width = width;
                flow.Height = Math.Max(300, pageHost.ClientSize.Height - 8);
                foreach (Control child in flow.Controls)
                {
                    if (child is Panel card)
                    {
                        card.Width = width - 12;
                        foreach (Control nested in card.Controls)
                        {
                            if (nested == processList) processList.Width = Math.Max(280, card.Width - 40);
                            if (nested is FlowLayoutPanel row) row.Width = Math.Max(280, card.Width - 40);
                        }
                    }
                    else if (child is FlowLayoutPanel stats)
                    {
                        stats.Width = width - 12;
                        int each = Math.Max(120, (stats.ClientSize.Width - 32) / 3);
                        foreach (Control stat in stats.Controls) stat.Width = each;
                    }
                }
            }
        }
    }

    private string ReplayDirectory
    {
        get
        {
            string config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FrameRush", "replay-settings.json");
            try
            {
                if (File.Exists(config))
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(config));
                    if (doc.RootElement.TryGetProperty("directory", out var d) && !string.IsNullOrWhiteSpace(d.GetString())) return d.GetString()!;
                }
            }
            catch { }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "FrameRush Clips");
        }
    }

    private string ReplaySettingsPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FrameRush", "replay-settings.json");

    private void LoadReplaySettings()
    {
        try
        {
            if (!File.Exists(ReplaySettingsPath)) return;
            using var doc = JsonDocument.Parse(File.ReadAllText(ReplaySettingsPath));
            if (doc.RootElement.TryGetProperty("duration", out var duration) && duration.TryGetInt32(out int seconds)) replayDurationSeconds = seconds == 30 ? 30 : 60;
            if (doc.RootElement.TryGetProperty("hotkey", out var key) && Enum.TryParse<Keys>(key.GetString(), true, out var parsed) && (int)parsed >= (int)Keys.F1 && (int)parsed <= (int)Keys.F12) replayHotkey = parsed;
            if (doc.RootElement.TryGetProperty("audio", out var audio))
            {
                var loaded = audio.Deserialize<AudioMixerSettings>();
                if (loaded != null)
                {
                    audioMixerSettings.DesktopAudioEnabled = loaded.DesktopAudioEnabled;
                    audioMixerSettings.DesktopVolume = loaded.DesktopVolume;
                    audioMixerSettings.MasterVolume = loaded.MasterVolume;
                    audioMixerSettings.Microphones = loaded.Microphones ?? new List<MicrophoneChannel>();
                    replayEngine.AudioSettings = audioMixerSettings;
                }
            }
        }
        catch { }
    }

    private void SaveReplaySettings(string? directory = null)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ReplaySettingsPath)!);
            string existingDirectory = directory ?? ReplayDirectory;
            replayEngine.AudioSettings = audioMixerSettings;
            File.WriteAllText(ReplaySettingsPath, JsonSerializer.Serialize(new { directory = existingDirectory, duration = replayDurationSeconds, hotkey = replayHotkey.ToString(), audio = audioMixerSettings }, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { MessageBox.Show("Could not save replay settings: " + ex.Message, "FrameRush", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private void SaveReplayDirectory(string directory) => SaveReplaySettings(directory);

    private void RegisterReplayHotkey()
    {
        if (!IsHandleCreated) return;
        UnregisterReplayHotkey();
        hotkeyRegistered = RegisterHotKey(Handle, 0xF909, 0, (uint)replayHotkey);
        if (!hotkeyRegistered && replayStatusLabel != null) replayStatusLabel.Text = $"Could not register global {replayHotkey} hotkey (another app may own it).";
    }

    private void UnregisterReplayHotkey()
    {
        if (hotkeyRegistered && IsHandleCreated) UnregisterHotKey(Handle, 0xF909);
        hotkeyRegistered = false;
    }

    private void BuildHub()
    {
        var f = PageFlow(); pageHost.Controls.Add(f);
        var welcome = Card("Welcome to FrameRush", "Your gaming hub for Minecraft performance, replay capture and saved clips. Choose a workspace from the sidebar.", 132);
        AddText(welcome, "RED / ORANGE EDITION   •   WINDOWS 11   •   MINECRAFT", 21, 91, welcome.Width - 45, true);
        f.Controls.Add(welcome);
        var stats = new FlowLayoutPanel { Width = Math.Max(360, pageHost.ClientSize.Width - 48), Height = 112, WrapContents = false, BackColor = Bg, Margin = new Padding(0, 0, 0, 14) };
        stats.Controls.Add(StatCard("CPU", "Monitoring")); stats.Controls.Add(StatCard("SYSTEM MEMORY", "Reading…")); stats.Controls.Add(StatCard("MINECRAFT", "Detecting…")); f.Controls.Add(stats);
        var actions = Card("Quick access", "Open the tools you use most. Each section has its own controls and status.", 150);
        var row = new FlowLayoutPanel { Location = new Point(20, 88), Width = actions.Width - 40, Height = 42, BackColor = PanelBg, WrapContents = true };
        foreach (var (label, target) in new[] { ("Game Boost", "Game Boost"), ("Recording", "Recording"), ("Live Preview", "Live Preview"), ("Clip Library", "Clip Library") })
        {
            var b = MakeButton(label, label == "Recording"); b.Click += (_, _) => Navigate(target); row.Controls.Add(b);
        }
        actions.Controls.Add(row); f.Controls.Add(actions);
        var game = Card("Minecraft detection", "Refresh the process list to identify Badlion or another Minecraft Java process. Select the correct PID before applying a boost.", 280);
        processList.Location = new Point(20, 78); processList.Width = game.Width - 40; processList.Height = 115; game.Controls.Add(processList);
        var buttons = new FlowLayoutPanel { Location = new Point(20, 202), Width = game.Width - 40, Height = 42, BackColor = PanelBg };
        buttons.Controls.Add(refreshButton); buttons.Controls.Add(boostButton); game.Controls.Add(buttons);
        f.Controls.Add(game);
    }

    private void BuildRecordingPage()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, BackColor = Bg, ColumnCount = 1, RowCount = 4,
            Padding = new Padding(0, 0, 10, 12), Margin = Padding.Empty, AutoScroll = true
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 370));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 300));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 170));
        pageHost.Controls.Add(root);

        // Live status strip: every value comes from the real capture engine.
        var status = new Panel { Dock = DockStyle.Fill, BackColor = PanelBg, Margin = new Padding(0, 0, 0, 12), Padding = new Padding(16) };
        var statusTitle = new Label { Text = "REPLAY STUDIO", ForeColor = TextMain, Font = new Font("Segoe UI", 12, FontStyle.Bold), AutoSize = true, Location = new Point(16, 12) };
        replayStatusLabel = new Label { Text = replayEngine.Status, ForeColor = TextMuted, Font = new Font("Segoe UI", 9), AutoSize = true, Location = new Point(17, 42) };
        var statusRight = new Label { Text = $"{replayHotkey}  •  {replayDurationSeconds}s replay", ForeColor = Accent2, Font = new Font("Segoe UI", 9, FontStyle.Bold), AutoSize = true, Anchor = AnchorStyles.Top | AnchorStyles.Right, Location = new Point(Math.Max(520, pageHost.ClientSize.Width - 245), 25) };
        status.Controls.Add(statusTitle); status.Controls.Add(replayStatusLabel); status.Controls.Add(statusRight);
        root.Controls.Add(status, 0, 0);

        // OBS-inspired three-dock workspace.
        var workspace = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, BackColor = Bg,
            Margin = new Padding(0, 0, 0, 12), Padding = Padding.Empty
        };
        workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 19));
        workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 49));
        workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
        root.Controls.Add(workspace, 0, 1);

        var profile = CreateStudioDock("CAPTURE PROFILE", "Automatic game detection");
        var profileInfo = new Label
        {
            Text = "MINECRAFT REPLAY\r\n\r\nFrameRush watches for the configured Minecraft / Badlion Java process and starts capture when detected.\r\n\r\nCapture source\r\nWindows desktop (Desktop Duplication)",
            Dock = DockStyle.Fill, ForeColor = TextMuted, Font = new Font("Segoe UI", 8.5f),
            Padding = new Padding(12), BackColor = PanelBg
        };
        profile.Controls.Add(profileInfo);
        workspace.Controls.Add(profile, 0, 0);

        var preview = CreateStudioDock("PREVIEW", "Actual capture preview is not available in this build");
        var previewCanvas = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(8, 9, 12), Margin = new Padding(10) };
        var previewLabel = new Label
        {
            Text = "LIVE PREVIEW UNAVAILABLE\r\n\r\nCapture runs in the background.\r\nNo simulated gameplay or fake preview is displayed.",
            Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = TextMuted, Font = new Font("Segoe UI", 10, FontStyle.Bold)
        };
        previewCanvas.Controls.Add(previewLabel);
        preview.Controls.Add(previewCanvas);
        workspace.Controls.Add(preview, 1, 0);

        var mixerDock = CreateStudioDock("AUDIO MIXER", "Independent source gain • master output");
        var mixerBody = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            AutoScroll = true, BackColor = PanelBg, Padding = new Padding(9)
        };
        mixerDock.Controls.Add(mixerBody);
        BuildAudioMixer(mixerBody);
        workspace.Controls.Add(mixerDock, 2, 0);

        // Source and replay-control docks.
        var lower = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Bg, Margin = new Padding(0, 0, 0, 12) };
        lower.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        lower.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        root.Controls.Add(lower, 0, 2);

        var sources = CreateStudioDock("SOURCES", "Active inputs configured for the replay engine");
        var sourceText = new Label
        {
            Dock = DockStyle.Fill, ForeColor = TextMuted, Font = new Font("Segoe UI", 8.5f),
            Padding = new Padding(12), Text =
                "VIDEO  •  Windows desktop capture (ddagrab)\r\n" +
                (replayEngine.AudioSettings.DesktopAudioEnabled ? "AUDIO  •  Desktop loopback enabled\r\n" : "AUDIO  •  Desktop loopback disabled\r\n") +
                $"MICROPHONES  •  {audioMixerSettings.Microphones.Count(m => m.Enabled)} enabled input(s)\r\n\r\n" +
                "Use the Audio Mixer dock to add, remove, enable or configure microphone inputs."
        };
        sources.Controls.Add(sourceText);
        lower.Controls.Add(sources, 0, 0);

        var controls = CreateStudioDock("REPLAY CONTROLS", "Rolling buffer and clip destination");
        var controlBody = new Panel { Dock = DockStyle.Fill, BackColor = PanelBg, Padding = new Padding(12) };
        var saveNow = MakeButton("SAVE REPLAY  •  " + replayHotkey, true);
        saveNow.Width = 190; saveNow.Location = new Point(12, 12);
        saveNow.Click += async (_, _) => await SaveReplayFromHotkeyAsync();
        controlBody.Controls.Add(saveNow);
        var duration = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(215, 16), Width = 125, BackColor = PanelAlt, ForeColor = TextMain };
        duration.Items.AddRange(new object[] { "30 seconds", "60 seconds" });
        duration.SelectedIndex = replayDurationSeconds == 30 ? 0 : 1;
        duration.SelectedIndexChanged += (_, _) => { replayDurationSeconds = duration.SelectedIndex == 0 ? 30 : 60; SaveReplaySettings(); };
        controlBody.Controls.Add(duration);
        var hotkey = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(350, 16), Width = 75, BackColor = PanelAlt, ForeColor = TextMain };
        hotkey.Items.AddRange(Enumerable.Range(1, 12).Select(i => "F" + i).Cast<object>().ToArray());
        hotkey.SelectedItem = replayHotkey.ToString();
        hotkey.SelectedIndexChanged += (_, _) =>
        {
            if (hotkey.SelectedItem is string value && Enum.TryParse<Keys>(value, out var key))
            {
                replayHotkey = key; RegisterReplayHotkey(); SaveReplaySettings();
                saveNow.Text = "SAVE REPLAY  •  " + replayHotkey;
                statusRight.Text = $"{replayHotkey}  •  {replayDurationSeconds}s replay";
            }
        };
        controlBody.Controls.Add(hotkey);
        replayDetailsLabel = new Label
        {
            Text = $"Buffer: {(replayEngine.IsRunning ? replayEngine.BufferedSeconds + " completed segments" : "inactive")}   •   {replayEngine.Encoder}   •   {replayEngine.Resolution} / {replayEngine.Fps} FPS target",
            ForeColor = TextMuted, AutoSize = true, Location = new Point(14, 62), Font = new Font("Segoe UI", 8.5f)
        };
        controlBody.Controls.Add(replayDetailsLabel);
        replayMinecraftLabel = new Label { Text = "Minecraft detection: " + gameStatus.Text, ForeColor = TextMuted, AutoSize = true, Location = new Point(14, 86), Font = new Font("Segoe UI", 8.5f) };
        controlBody.Controls.Add(replayMinecraftLabel);
        replayLastSavedLabel = new Label { Text = "Last saved: " + lastSavedReplay, ForeColor = TextMuted, AutoSize = true, Location = new Point(14, 110), Font = new Font("Segoe UI", 8.5f) };
        controlBody.Controls.Add(replayLastSavedLabel);
        controls.Controls.Add(controlBody);
        lower.Controls.Add(controls, 1, 0);

        var diagnostics = CreateStudioDock("ENGINE DIAGNOSTICS", "Real FFmpeg / capture engine state");
        var diagnosticText = new Label
        {
            Dock = DockStyle.Fill, ForeColor = TextMuted, Font = new Font("Segoe UI", 8.5f), Padding = new Padding(12),
            Text = $"Status: {replayEngine.Status}\r\nEncoder: {replayEngine.Encoder}\r\nResolution: {replayEngine.Resolution}\r\nFPS target: {replayEngine.Fps}\r\nLast error: {(string.IsNullOrWhiteSpace(replayEngine.LastError) ? "None" : replayEngine.LastError)}"
        };
        diagnostics.Controls.Add(diagnosticText);
        root.Controls.Add(diagnostics, 0, 3);
    }

    private Panel CreateStudioDock(string title, string subtitle)
    {
        var dock = new Panel { Dock = DockStyle.Fill, BackColor = PanelBg, Margin = new Padding(0, 0, 10, 0), Padding = new Padding(0) };
        var header = new Panel { Dock = DockStyle.Top, Height = 54, BackColor = PanelAlt };
        header.Controls.Add(new Label { Text = title, AutoSize = true, ForeColor = TextMain, Font = new Font("Segoe UI", 9, FontStyle.Bold), Location = new Point(12, 8) });
        header.Controls.Add(new Label { Text = subtitle, AutoSize = true, ForeColor = TextMuted, Font = new Font("Segoe UI", 7.5f), Location = new Point(12, 29) });
        dock.Controls.Add(header);
        return dock;
    }

    private void BuildAudioMixer(FlowLayoutPanel host)
    {
        var desktop = CreateMixerChannel("DESKTOP AUDIO", "Windows output loopback", audioMixerSettings.DesktopAudioEnabled, audioMixerSettings.DesktopVolume,
            enabled => { audioMixerSettings.DesktopAudioEnabled = enabled; SaveReplaySettings(); },
            volume => { audioMixerSettings.DesktopVolume = volume; SaveReplaySettings(); });
        host.Controls.Add(desktop);

        var masterPanel = new Panel { Width = Math.Max(260, host.ClientSize.Width - 30), Height = 74, BackColor = PanelAlt, Margin = new Padding(0, 0, 0, 7), Padding = new Padding(8) };
        masterPanel.Controls.Add(new Label { Text = "MASTER OUTPUT", AutoSize = true, ForeColor = TextMain, Font = new Font("Segoe UI", 8, FontStyle.Bold), Location = new Point(8, 7) });
        var masterValue = new Label { Text = audioMixerSettings.MasterVolume + "%", AutoSize = true, ForeColor = Accent2, Location = new Point(215, 8) };
        masterPanel.Controls.Add(masterValue);
        var master = new TrackBar { Minimum = 0, Maximum = 100, Value = Math.Clamp(audioMixerSettings.MasterVolume, 0, 100), TickFrequency = 25, Location = new Point(5, 28), Width = 235, Height = 38, BackColor = PanelAlt };
        master.ValueChanged += (_, _) => { audioMixerSettings.MasterVolume = master.Value; masterValue.Text = master.Value + "%"; SaveReplaySettings(); };
        masterPanel.Controls.Add(master);
        host.Controls.Add(masterPanel);

        var micHeader = new Panel { Width = Math.Max(260, host.ClientSize.Width - 30), Height = 38, BackColor = PanelAlt, Margin = new Padding(0, 5, 0, 5) };
        micHeader.Controls.Add(new Label { Text = "MICROPHONE INPUTS", AutoSize = true, ForeColor = TextMain, Font = new Font("Segoe UI", 8, FontStyle.Bold), Location = new Point(8, 11) });
        var add = MakeButton("+ ADD", true); add.Width = 76; add.Height = 27; add.Location = new Point(Math.Max(170, micHeader.Width - 88), 5);
        add.Click += async (_, _) =>
        {
            try
            {
                var devices = await replayEngine.EnumerateMicrophonesAsync();
                if (devices.Count == 0) { if (audioDeviceStatus != null) audioDeviceStatus.Text = "No DirectShow microphone inputs detected. Check Windows microphone permissions and drivers."; return; }
                string selected = devices.FirstOrDefault(d => !audioMixerSettings.Microphones.Any(m => m.DeviceName.Equals(d, StringComparison.OrdinalIgnoreCase))) ?? devices[0];
                audioMixerSettings.Microphones.Add(new MicrophoneChannel { DeviceName = selected, DisplayName = "Microphone " + (audioMixerSettings.Microphones.Count + 1), Volume = 100, Enabled = true });
                SaveReplaySettings(); RenderMicrophoneRows(devices);
                if (audioDeviceStatus != null) audioDeviceStatus.Text = devices.Count + " input device(s) detected.";
            }
            catch (Exception ex) { if (audioDeviceStatus != null) audioDeviceStatus.Text = "Microphone detection failed: " + ex.Message; }
        };
        micHeader.Controls.Add(add);
        host.Controls.Add(micHeader);

        microphoneRows = new FlowLayoutPanel
        {
            Width = Math.Max(260, host.ClientSize.Width - 30), Height = 126, AutoScroll = true,
            FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = PanelBg, Padding = new Padding(0), Margin = new Padding(0)
        };
        host.Controls.Add(microphoneRows);
        var refresh = MakeButton("Refresh input devices"); refresh.Width = 160; refresh.Height = 29;
        refresh.Click += async (_, _) =>
        {
            try { var devices = await replayEngine.EnumerateMicrophonesAsync(); RenderMicrophoneRows(devices); if (audioDeviceStatus != null) audioDeviceStatus.Text = devices.Count + " microphone device(s) detected."; }
            catch (Exception ex) { if (audioDeviceStatus != null) audioDeviceStatus.Text = "Device refresh failed: " + ex.Message; }
        };
        host.Controls.Add(refresh);
        audioDeviceStatus = new Label { Text = "Detecting microphone inputs…", AutoSize = true, ForeColor = TextMuted, Font = new Font("Segoe UI", 7.5f), Margin = new Padding(2, 4, 2, 2) };
        host.Controls.Add(audioDeviceStatus);
        var note = new Label { Text = "Game audio is currently included in Desktop Audio. Separate Minecraft-only audio requires Windows per-process loopback capture.", AutoSize = true, MaximumSize = new Size(Math.Max(250, host.ClientSize.Width - 35), 0), ForeColor = TextMuted, Font = new Font("Segoe UI", 7.5f), Margin = new Padding(2, 5, 2, 2) };
        host.Controls.Add(note);
        _ = LoadAndRenderMicrophonesAsync();
    }

    private Panel CreateMixerChannel(string title, string subtitle, bool isEnabled, int volume, Action<bool> onEnabled, Action<int> onVolume)
    {
        var panel = new Panel { Width = 300, Height = 88, BackColor = PanelAlt, Margin = new Padding(0, 0, 0, 7), Padding = new Padding(8) };
        var enabled = new CheckBox { Text = title, Checked = isEnabled, AutoSize = true, ForeColor = TextMain, Font = new Font("Segoe UI", 8, FontStyle.Bold), Location = new Point(7, 6) };
        enabled.CheckedChanged += (_, _) => onEnabled(enabled.Checked);
        panel.Controls.Add(enabled);
        panel.Controls.Add(new Label { Text = subtitle, AutoSize = true, ForeColor = TextMuted, Font = new Font("Segoe UI", 7), Location = new Point(8, 27) });
        var value = new Label { Text = volume + "%", AutoSize = true, ForeColor = Accent2, Font = new Font("Segoe UI", 7, FontStyle.Bold), Location = new Point(225, 7) };
        panel.Controls.Add(value);
        var level = new TrackBar { Minimum = 0, Maximum = 100, Value = Math.Clamp(volume, 0, 100), TickFrequency = 25, Location = new Point(4, 43), Width = 245, Height = 38, BackColor = PanelAlt };
        level.ValueChanged += (_, _) => { value.Text = level.Value + "%"; onVolume(level.Value); };
        panel.Controls.Add(level);
        return panel;
    }

    private async Task LoadAndRenderMicrophonesAsync()
    {
        try { var devices = await replayEngine.EnumerateMicrophonesAsync(); RenderMicrophoneRows(devices); if (audioDeviceStatus != null) audioDeviceStatus.Text = devices.Count + " microphone device(s) detected."; }
        catch (Exception ex) { if (audioDeviceStatus != null) audioDeviceStatus.Text = "Microphone enumeration unavailable: " + ex.Message; }
    }

    private void RenderMicrophoneRows(IReadOnlyList<string> devices)
    {
        if (microphoneRows == null || microphoneRows.IsDisposed) return;
        microphoneRows.SuspendLayout(); microphoneRows.Controls.Clear();
        foreach (var mic in audioMixerSettings.Microphones.ToList())
        {
            var row = new Panel { Width = Math.Max(245, microphoneRows.ClientSize.Width - 22), Height = 88, BackColor = PanelAlt, Margin = new Padding(0, 0, 0, 6) };
            var enabled = new CheckBox { Checked = mic.Enabled, Text = mic.DisplayName, ForeColor = TextMain, AutoSize = true, Location = new Point(7, 5), Font = new Font("Segoe UI", 8, FontStyle.Bold) };
            enabled.CheckedChanged += (_, _) => { mic.Enabled = enabled.Checked; SaveReplaySettings(); };
            row.Controls.Add(enabled);
            var device = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(7, 28), Width = Math.Max(135, row.Width - 82), BackColor = PanelBg, ForeColor = TextMain, Font = new Font("Segoe UI", 7.5f) };
            foreach (string name in devices) device.Items.Add(name);
            if (device.Items.Contains(mic.DeviceName)) device.SelectedItem = mic.DeviceName;
            else if (device.Items.Count > 0) device.SelectedIndex = 0;
            device.SelectedIndexChanged += (_, _) => { if (device.SelectedItem is string value) { mic.DeviceName = value; SaveReplaySettings(); } };
            row.Controls.Add(device);
            var level = new TrackBar { Minimum = 0, Maximum = 100, Value = Math.Clamp(mic.Volume, 0, 100), TickFrequency = 25, Location = new Point(4, 51), Width = Math.Max(130, row.Width - 80), Height = 34, BackColor = PanelAlt };
            level.ValueChanged += (_, _) => { mic.Volume = level.Value; SaveReplaySettings(); };
            row.Controls.Add(level);
            var remove = MakeButton("×"); remove.Location = new Point(row.Width - 54, 26); remove.Width = 42; remove.Height = 29;
            remove.Click += (_, _) => { audioMixerSettings.Microphones.Remove(mic); SaveReplaySettings(); RenderMicrophoneRows(devices); };
            row.Controls.Add(remove);
            microphoneRows.Controls.Add(row);
        }
        if (audioMixerSettings.Microphones.Count == 0)
            microphoneRows.Controls.Add(new Label { Text = "No microphone inputs added. Select + ADD to create a channel.", AutoSize = true, ForeColor = TextMuted, Padding = new Padding(5, 12, 0, 0) });
        microphoneRows.ResumeLayout();
        replayEngine.AudioSettings = audioMixerSettings;
    }

    private void BuildPreviewPage()
    {
        var f = PageFlow(); pageHost.Controls.Add(f);
        var preview = Card("Live recording preview", "The replay engine records the Windows desktop in the background. An embedded live video preview is not implemented in this source update.", 430);
        var canvas = new Panel { Location = new Point(20, 82), Width = preview.Width - 40, Height = 300, BackColor = Color.FromArgb(8, 9, 12), BorderStyle = BorderStyle.FixedSingle };
        var label = new Label { Text = "LIVE PREVIEW NOT IMPLEMENTED\r\n\r\nReplay capture can run in the background without an embedded preview.", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = TextMuted, Font = new Font("Segoe UI", 11, FontStyle.Bold) };
        canvas.Controls.Add(label); preview.Controls.Add(canvas);
        AddText(preview, "No fake preview is shown when capture is stopped.", 21, 395, preview.Width - 45);
        f.Controls.Add(preview);
    }

    private void BuildClipLibraryPage()
    {
        var f = PageFlow(); pageHost.Controls.Add(f);
        var library = Card("Previous clips", "Saved MKV replay files from your configured FrameRush clip directory.", 390);
        var path = AddText(library, ReplayDirectory, 21, 77, library.Width - 45);
        var list = new ListBox { Location = new Point(20, 105), Width = library.Width - 40, Height = 205, BackColor = PanelAlt, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle };
        void LoadClips()
        {
            list.Items.Clear();
            try
            {
                Directory.CreateDirectory(ReplayDirectory);
                foreach (var file in Directory.GetFiles(ReplayDirectory, "fm-replay*.mkv").OrderByDescending(File.GetLastWriteTime))
                    list.Items.Add(file);
            }
            catch (Exception ex) { path.Text = "Could not read clip directory: " + ex.Message; }
        }
        var refresh = MakeButton("Refresh clips"); refresh.Location = new Point(20, 323); refresh.Click += (_, _) => LoadClips();
        var play = MakeButton("Play selected", true); play.Location = new Point(150, 323);
        play.Click += (_, _) => { if (list.SelectedItem is string file) OpenMediaFile(file); };
        list.DoubleClick += (_, _) => { if (list.SelectedItem is string file) OpenMediaFile(file); };
        library.Controls.Add(list); library.Controls.Add(refresh); library.Controls.Add(play); f.Controls.Add(library); LoadClips();
    }

    private void BuildMediaPlayerPage()
    {
        var f = PageFlow(); pageHost.Controls.Add(f);
        var player = Card("Media player", "Select a saved FrameRush MKV clip and open it in the Windows default media player. MKV playback depends on the codecs installed on your PC.", 205);
        var file = new TextBox { Location = new Point(20, 100), Width = Math.Max(250, player.Width - 190), ReadOnly = true, BackColor = PanelAlt, ForeColor = TextMain };
        var browse = MakeButton("Choose clip…"); browse.Location = new Point(player.Width - 145, 96);
        browse.Click += (_, _) =>
        {
            using var dialog = new OpenFileDialog { Filter = "FrameRush clips (*.mkv)|*.mkv|Video files|*.mp4;*.mkv;*.avi;*.mov|All files|*.*", InitialDirectory = ReplayDirectory };
            if (dialog.ShowDialog(this) == DialogResult.OK) file.Text = dialog.FileName;
        };
        var play = MakeButton("Open in media player", true); play.Location = new Point(20, 148);
        play.Click += (_, _) => { if (File.Exists(file.Text)) OpenMediaFile(file.Text); else MessageBox.Show("Choose an existing clip first.", "FrameRush", MessageBoxButtons.OK, MessageBoxIcon.Information); };
        player.Controls.Add(file); player.Controls.Add(browse); player.Controls.Add(play); f.Controls.Add(player);
    }

    private void OpenMediaFile(string file)
    {
        try { Process.Start(new ProcessStartInfo(file) { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show("Could not open clip: " + ex.Message, "FrameRush", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private void BuildOverview()
    {
        var f = PageFlow(); pageHost.Controls.Add(f);
        var stats = new FlowLayoutPanel { Width = Math.Max(650, content.ClientSize.Width - 80), Height = 112, AutoSize = false, WrapContents = false, BackColor = Bg, Margin = new Padding(0, 0, 0, 14) };
        stats.Controls.Add(StatCard("CPU", "Reading…")); stats.Controls.Add(StatCard("SYSTEM MEMORY", "Reading…")); stats.Controls.Add(StatCard("MINECRAFT", "Not detected")); f.Controls.Add(stats);
        var game = Card("Detected game", "FrameRush searches Java process metadata for Minecraft and Badlion instead of selecting an arbitrary javaw.exe.", 340);
        game.Controls.Add(processList); processList.Location = new Point(20, 78); processList.Width = game.Width - 40;
        gameStatus.Location = new Point(22, 318); gameMetrics.Location = new Point(22, 294);
        game.Controls.Add(gameMetrics); game.Controls.Add(gameStatus);
        var buttons = new FlowLayoutPanel { Location = new Point(20, 258), Width = game.Width - 40, Height = 42, BackColor = PanelBg };
        buttons.Controls.Add(refreshButton); buttons.Controls.Add(boostButton); buttons.Controls.Add(restoreButton); game.Controls.Add(buttons);
        f.Controls.Add(game);
        var note = Card("What FrameRush changes", "Only the selected Minecraft Java process priority is changed to Above Normal. The previous value is checkpointed and restored. This may help scheduling contention, but cannot fix thermal throttling, GPU limits, server lag or poor JVM settings.", 112);
        f.Controls.Add(note);
    }

    private Control StatCard(string name, string value)
    {
        var p = new Panel { Width = Math.Max(185, (Math.Max(650, content.ClientSize.Width - 80) - 28) / 3), Height = 96, BackColor = PanelBg, Margin = new Padding(0, 0, 14, 0), Padding = new Padding(15) };
        p.Controls.Add(new Label { Text = name, AutoSize = true, ForeColor = TextMuted, Font = new Font("Segoe UI", 8, FontStyle.Bold), Location = new Point(15, 13) });
        p.Controls.Add(new Label { Text = value, AutoSize = true, ForeColor = Accent2, Font = new Font("Segoe UI", 15, FontStyle.Bold), Location = new Point(15, 39), Name = "value" });
        return p;
    }

    private void BuildGameBoost()
    {
        var f = PageFlow(); pageHost.Controls.Add(f);
        var p = Card("Minecraft process", "Choose the Java process whose command line contains Minecraft / Badlion identifiers. If detection is ambiguous, select it manually.", 350);
        p.Controls.Add(processList); processList.Location = new Point(20, 78); processList.Width = p.Width - 40;
        var buttons = new FlowLayoutPanel { Location = new Point(20, 260), Width = p.Width - 40, Height = 42, BackColor = PanelBg };
        buttons.Controls.Add(refreshButton); buttons.Controls.Add(boostButton); buttons.Controls.Add(restoreButton); p.Controls.Add(buttons);
        gameStatus.Location = new Point(22, 310); p.Controls.Add(gameStatus); f.Controls.Add(p);
        var detailsCard = Card("Safe game boost", "Sets only the selected process priority to Above Normal. No Real-Time priority, affinity pinning, process killing, registry edits, service disabling or forced RAM clearing.", 145);
        AddText(detailsCard, "Use this only if another process is competing for CPU time. On a thermally limited laptop, higher scheduling priority does not create extra CPU or GPU capacity.", 21, 78, detailsCard.Width - 45);
        f.Controls.Add(detailsCard);
    }

    private void BuildCpuPage()
    {
        var f = PageFlow(); pageHost.Controls.Add(f);
        var p = Card("CPU monitoring", "Live CPU utilisation is estimated from the selected Java process CPU time over the monitoring interval.", 145);
        cpuReadout.Location = new Point(22, 83); p.Controls.Add(cpuReadout); f.Controls.Add(p);
        var opt = Card("CPU scheduling", "The only currently supported CPU-side change is reversible process priority. Windows power plans, core parking and firmware settings are intentionally left untouched.", 160);
        var b = MakeButton("Set Minecraft to Above Normal", true); b.Location = new Point(20, 91); b.Click += (_, _) => ApplyGameBoost(); opt.Controls.Add(b);
        var r = MakeButton("Restore previous priority"); r.Location = new Point(245, 91); r.Click += (_, _) => RestoreAll(); opt.Controls.Add(r); f.Controls.Add(opt);
    }

    private void BuildMemoryPage()
    {
        var f = PageFlow(); pageHost.Controls.Add(f);
        var p = Card("Memory pressure", "System RAM and selected Java process working set are measured live. Working set is not the same as Java heap usage.", 150);
        memoryReadout.Location = new Point(22, 84); p.Controls.Add(memoryReadout); f.Controls.Add(p);
        var advice = Card("Java memory guidance", "Do not force-clear standby lists or empty working sets: Windows will often need to reload the same data, causing more stutter. Avoid assigning a huge -Xmx value on a 16 GB machine; leave memory for Windows, the launcher, graphics and background apps.", 155);
        AddText(advice, "For Minecraft 1.8.9, tune the launcher's Java arguments only after checking actual heap use and GC pauses. FrameRush will not rewrite Badlion's JVM arguments automatically.", 21, 92, advice.Width - 45); f.Controls.Add(advice);
    }

    private void BuildNetworkPage()
    {
        var f = PageFlow(); pageHost.Controls.Add(f);
        var p = Card("One-click network maintenance", "Flushes the Windows DNS resolver cache, then refreshes adapter and DNS information. It does not change DNS providers, reset Winsock, renew your IP or disconnect your network.", 190);
        var flush = MakeButton("Flush DNS & refresh network", true); flush.Location = new Point(20, 104); flush.Click += async (_, _) => await FlushDnsAsync(); p.Controls.Add(flush);
        networkStatus.Location = new Point(22, 151); p.Controls.Add(networkStatus); f.Controls.Add(p);
        var test = Card("Server latency test", "ICMP ping may be blocked or deprioritised by some game servers. Results are diagnostics, not a guarantee of Minecraft in-game latency.", 190);
        hostInput.Location = new Point(20, 105); test.Controls.Add(hostInput);
        var ping = MakeButton("Run 5 ping tests", true); ping.Location = new Point(300, 100); ping.Click += async (_, _) => await TestPingAsync(); test.Controls.Add(ping);
        AddText(test, "Target host", 20, 80); f.Controls.Add(test);
        var info = Card("Network adapter & DNS", "Active interface details detected from Windows.", 170);
        networkReadout.Location = new Point(22, 78); info.Controls.Add(networkReadout); f.Controls.Add(info);
        RefreshNetworkInfo();
    }

    private void BuildSystemPage()
    {
        var f = PageFlow(); pageHost.Controls.Add(f);
        var p = Card("Detected hardware", "Values are read from Windows at runtime. They are not hardcoded to the example PC.", 220);
        systemReadout.Location = new Point(22, 82); p.Controls.Add(systemReadout); f.Controls.Add(p); UpdateSystemInfo();
    }

    private void BuildSettingsPage()
    {
        var f = PageFlow(); pageHost.Controls.Add(f);
        var p = Card("Optimisation safety", "FrameRush uses reversible, process-scoped changes. The app restores tracked priorities on exit and attempts recovery on the next launch after an interrupted session.", 175);
        var restore = MakeButton("Restore all tracked changes", true); restore.Location = new Point(20, 102); restore.Click += (_, _) => RestoreAll(); p.Controls.Add(restore); f.Controls.Add(p);
        var s = Card("Build & application", "FrameRush is a self-contained Windows x64 WinForms application. SetupAndRun.bat downloads the official .NET 8 SDK locally if it is missing, then publishes the EXE.", 145);
        AddText(s, "Native Windows title-bar controls are enabled: minimise, maximise/restore and close are handled by Windows.", 21, 83, s.Width - 45); f.Controls.Add(s);
        settingsStatus.Text = $"Restore checkpoint: {backupFile}"; var statusCard = Card("Restore checkpoint", "Location of the local priority backup file.", 100); AddText(statusCard, settingsStatus.Text, 21, 73, statusCard.Width - 45); f.Controls.Add(statusCard);
    }

    private void RefreshJavaProcesses()
    {
        int keep = processList.SelectedItems.Count > 0 && int.TryParse(processList.SelectedItems[0].SubItems[1].Text, out int oldPid) ? oldPid : selectedPid;
        processList.BeginUpdate(); processList.Items.Clear();
        foreach (var proc in Process.GetProcesses().OrderBy(p => p.Id))
        {
            try
            {
                if (!proc.ProcessName.Equals("javaw", StringComparison.OrdinalIgnoreCase) && !proc.ProcessName.Equals("java", StringComparison.OrdinalIgnoreCase)) continue;
                var metadata = ReadProcessMetadata(proc.Id);
                string cmd = metadata.CommandLine;
                string shortCmd = string.IsNullOrWhiteSpace(cmd) ? "Java process (metadata unavailable)" : cmd + "  [" + Path.GetFileName(metadata.ExecutablePath) + "]";
                string searchable = cmd + " " + metadata.ExecutablePath;
                bool likely = IsMinecraftProcess(searchable);
                var item = new ListViewItem(likely ? "Minecraft candidate — " + Truncate(shortCmd, 90) : Truncate(shortCmd, 105));
                item.SubItems.Add(proc.Id.ToString()); item.SubItems.Add($"{proc.WorkingSet64 / 1048576d:0} MB");
                item.SubItems.Add(cpuSamples.ContainsKey(proc.Id) ? "Updating…" : "—");
                item.SubItems.Add(SafePriority(proc)); item.Tag = likely;
                if (proc.Id == keep) item.Selected = true;
                processList.Items.Add(item);
            }
            catch { }
            finally { proc.Dispose(); }
        }
        processList.EndUpdate();
        foreach (int pid in backups.Keys.ToArray())
        {
            try { using var p = Process.GetProcessById(pid); if (p.StartTime.ToUniversalTime().Ticks == backups[pid].StartTimeUtcTicks) continue; backups.Remove(pid); }
            catch { backups.Remove(pid); }
        }
        SaveBackups(); restoreButton.Enabled = backups.Count > 0;
        gameStatus.Text = processList.Items.Count == 0 ? "No Java process found. Start Minecraft / Badlion first." : processList.Items.Cast<ListViewItem>().Any(i => i.Tag is true) ? "Minecraft-like Java command line detected. Select the matching PID." : "Java processes found, but Minecraft could not be positively identified. Select manually.";
        UpdateSelectedMetrics();
    }

    private static bool IsMinecraftProcess(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        bool badlion = text.Contains("badlion", StringComparison.OrdinalIgnoreCase) || text.Contains("PRODUCTION4", StringComparison.OrdinalIgnoreCase);
        bool targetBuild = text.Contains("f8775e4", StringComparison.OrdinalIgnoreCase) || text.Contains("PRODUCTION4", StringComparison.OrdinalIgnoreCase);
        bool gameMain = text.Contains("net.minecraft.client.main.Main", StringComparison.OrdinalIgnoreCase) || text.Contains("net.minecraft.client.main", StringComparison.OrdinalIgnoreCase);
        bool launchMetadata = text.Contains("--gameDir", StringComparison.OrdinalIgnoreCase) || text.Contains("--assetsDir", StringComparison.OrdinalIgnoreCase) || text.Contains("minecraft", StringComparison.OrdinalIgnoreCase);
        bool version189 = text.Contains("1.8.9", StringComparison.OrdinalIgnoreCase);
        return targetBuild || (badlion && (gameMain || launchMetadata)) || (gameMain && version189);
    }

    private (string CommandLine, string ExecutablePath) ReadProcessMetadata(int pid)
    {
        try
        {
            string script = $"$p=Get-CimInstance Win32_Process -Filter 'ProcessId = {pid}'; if($p){{$p | Select-Object CommandLine,ExecutablePath | ConvertTo-Json -Compress}}";
            var psi = new ProcessStartInfo("powershell.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            psi.ArgumentList.Add("-NoProfile"); psi.ArgumentList.Add("-NonInteractive"); psi.ArgumentList.Add("-Command"); psi.ArgumentList.Add(script);
            using var p = Process.Start(psi); if (p == null) return ("", "");
            string output = p.StandardOutput.ReadToEnd(); if (!p.WaitForExit(1800)) { try { p.Kill(true); } catch { } return ("", ""); }
            using var doc = JsonDocument.Parse(output);
            string cmd = doc.RootElement.TryGetProperty("CommandLine", out var c) ? c.GetString() ?? "" : "";
            string exe = doc.RootElement.TryGetProperty("ExecutablePath", out var e) ? e.GetString() ?? "" : "";
            return (cmd, exe);
        }
        catch { return ("", ""); }
    }


    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";
    private static string SafePriority(Process p) { try { return p.PriorityClass.ToString(); } catch { return "Unknown"; } }

    private void UpdateSelectedMetrics()
    {
        if (processList.SelectedItems.Count == 0) { selectedPid = 0; gameMetrics.Text = "No process selected."; return; }
        var item = processList.SelectedItems[0]; int.TryParse(item.SubItems[1].Text, out selectedPid);
        gameMetrics.Text = $"Selected PID {selectedPid}  •  RAM {item.SubItems[2].Text}  •  CPU {item.SubItems[3].Text}  •  Priority {item.SubItems[4].Text}";
    }

    private void ApplyGameBoost()
    {
        if (processList.SelectedItems.Count == 0) { MessageBox.Show("Select the Minecraft Java process first.", "FrameRush", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
        if (!int.TryParse(processList.SelectedItems[0].SubItems[1].Text, out int pid)) return;
        try
        {
            using var p = Process.GetProcessById(pid);
            if (p.ProcessName is not ("java" or "javaw")) throw new InvalidOperationException("The selected process is no longer Java.");
            if (!backups.ContainsKey(pid)) backups[pid] = new ProcessBackup { Pid = pid, StartTimeUtcTicks = p.StartTime.ToUniversalTime().Ticks, PreviousPriority = p.PriorityClass };
            p.PriorityClass = ProcessPriorityClass.AboveNormal; SaveBackups(); restoreButton.Enabled = true;
            gameStatus.Text = $"Above Normal priority applied to PID {pid}. Previous setting is checkpointed.";
            RefreshJavaProcesses();
        }
        catch (Exception ex) { MessageBox.Show("Windows did not allow the process change. Try running normally first; do not use Real-Time priority.\n\n" + ex.Message, "Could not optimise process", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private void RestoreAll(bool showStatus = true)
    {
        int restored = 0;
        foreach (var b in backups.Values.ToArray())
        {
            try { using var p = Process.GetProcessById(b.Pid); if (p.StartTime.ToUniversalTime().Ticks != b.StartTimeUtcTicks) continue; p.PriorityClass = b.PreviousPriority; restored++; } catch { }
        }
        backups.Clear(); SaveBackups(); restoreButton.Enabled = false;
        if (showStatus && !IsDisposed) gameStatus.Text = $"Restored {restored} process setting(s).";
    }

    private void RestoreInterruptedChanges()
    {
        try
        {
            if (!File.Exists(backupFile)) return;
            var old = JsonSerializer.Deserialize<List<ProcessBackup>>(File.ReadAllText(backupFile)) ?? new();
            foreach (var b in old) try { using var p = Process.GetProcessById(b.Pid); if (p.ProcessName is "java" or "javaw" && p.StartTime.ToUniversalTime().Ticks == b.StartTimeUtcTicks) p.PriorityClass = b.PreviousPriority; } catch { }
            File.Delete(backupFile);
        }
        catch { }
    }

    private void SaveBackups()
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(backupFile)!); if (backups.Count == 0) { if (File.Exists(backupFile)) File.Delete(backupFile); } else File.WriteAllText(backupFile, JsonSerializer.Serialize(backups.Values.ToList())); }
        catch { }
    }

    private void UpdateLiveMetrics()
    {
        try
        {
            if (DateTime.UtcNow >= nextProcessScanUtc)
            {
                nextProcessScanUtc = DateTime.UtcNow.AddSeconds(5);
                RefreshJavaProcesses();
            }
            foreach (ListViewItem item in processList.Items)
            {
                if (!int.TryParse(item.SubItems[1].Text, out int pid)) continue;
                try
                {
                    using var p = Process.GetProcessById(pid); TimeSpan cpu = p.TotalProcessorTime; DateTime now = DateTime.UtcNow;
                    string value = "—";
                    if (cpuSamples.TryGetValue(pid, out var prior)) { double pct = (cpu - prior.Cpu).TotalMilliseconds / Math.Max(1, (now - prior.Time).TotalMilliseconds) / Environment.ProcessorCount * 100; value = Math.Clamp(pct, 0, 100).ToString("0.0") + "%"; }
                    cpuSamples[pid] = (cpu, now); item.SubItems[2].Text = $"{p.WorkingSet64 / 1048576d:0} MB"; item.SubItems[3].Text = value; item.SubItems[4].Text = SafePriority(p);
                }
                catch { }
            }
            UpdateSelectedMetrics();
            var selected = selectedPid > 0 ? cpuSamples.GetValueOrDefault(selectedPid) : default;
            cpuReadout.Text = selectedPid > 0 ? $"Selected Java PID: {selectedPid}   •   Process CPU: {(selected.Time == default ? "Sampling…" : "Live in process list")}" : "Select a Java process to monitor its CPU usage.";
            UpdateMemoryReadout();
            UpdateOverviewStats();
            UpdateReplayReadout();
            UpdateAutomaticReplayCapture();
        }
        catch { }
    }

    private void UpdateReplayReadout()
    {
        if (replayStatusLabel != null && !replayStartPending) replayStatusLabel.Text = string.IsNullOrEmpty(lastReplayError) ? replayEngine.Status : lastReplayError;
        if (replayDetailsLabel != null)
        {
            int buffered = replayEngine.IsRunning ? Math.Min(replayDurationSeconds, replayEngine.BufferedSeconds) : 0;
            replayDetailsLabel.Text = $"Engine: {replayEngine.Encoder}  •  Buffer: {buffered}s / {replayDurationSeconds}s  •  {replayEngine.Resolution} / {replayEngine.Fps} FPS target";
        }
        if (replayMinecraftLabel != null) replayMinecraftLabel.Text = "Minecraft detection: " + (processList.Items.Cast<ListViewItem>().Any(i => i.Tag is true) ? "Badlion / Minecraft Java process detected" : "Waiting for target Minecraft process");
        if (replayLastSavedLabel != null) replayLastSavedLabel.Text = "Last saved: " + lastSavedReplay;
    }

    private async void UpdateAutomaticReplayCapture()
    {
        if (replayStartPending) return;
        bool gameRunning = processList.Items.Cast<ListViewItem>().Any(i => i.Tag is true &&
            int.TryParse(i.SubItems[1].Text, out int pid) && IsProcessAlive(pid));
        if (gameRunning && replayEngine.IsRunning && !replayEngine.IsHealthy)
        {
            replayEngine.Stop("Capture stopped unexpectedly • waiting before automatic restart");
            nextCaptureRetryUtc = DateTime.UtcNow.AddSeconds(15);
        }
        if (gameRunning && !replayEngine.IsRunning && DateTime.UtcNow >= nextCaptureRetryUtc)
        {
            replayStartPending = true;
            try
            {
                if (replayStatusLabel != null) replayStatusLabel.Text = "Minecraft detected. Preparing low-overhead replay capture…";
                await replayEngine.StartAsync();
                if (replayStatusLabel != null) replayStatusLabel.Text = replayEngine.Status;
            }
            catch (Exception ex)
            {
                nextCaptureRetryUtc = DateTime.UtcNow.AddSeconds(15);
                if (replayStatusLabel != null) replayStatusLabel.Text = "Capture could not start: " + ex.Message;
            }
            finally { replayStartPending = false; }
        }
        else if (!gameRunning && replayEngine.IsRunning)
        {
            replayEngine.Stop();
            nextCaptureRetryUtc = DateTime.MinValue;
            if (replayStatusLabel != null) replayStatusLabel.Text = "Minecraft closed. Replay capture stopped.";
        }
    }

    private static bool IsProcessAlive(int pid)
    {
        try { using var p = Process.GetProcessById(pid); return !p.HasExited; }
        catch { return false; }
    }

    private void UpdateOverviewStats()
    {
        foreach (Control c in pageHost.Controls)
            if (c is FlowLayoutPanel flow)
                foreach (Control item in flow.Controls)
                    if (item is FlowLayoutPanel stats)
                        foreach (Control stat in stats.Controls)
                        {
                            var value = stat.Controls.OfType<Label>().FirstOrDefault(x => x.Name == "value"); if (value == null) continue;
                            string name = stat.Controls.OfType<Label>().FirstOrDefault()?.Text ?? "";
                            if (name == "CPU") value.Text = selectedPid > 0 && cpuSamples.TryGetValue(selectedPid, out var sample) ? "Process sampled" : "Monitoring";
                            if (name == "SYSTEM MEMORY") { var m = GetMemory(); value.Text = $"{m.Used:0.0} / {m.Total:0.0} GB"; }
                            if (name == "MINECRAFT") value.Text = selectedPid > 0 ? $"PID {selectedPid}" : "Not selected";
                        }
    }

    private (double Total, double Used, double Available) GetMemory()
    {
        var m = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (!GlobalMemoryStatusEx(ref m)) return (0, 0, 0);
        return (m.TotalPhys / 1073741824d, (m.TotalPhys - m.AvailPhys) / 1073741824d, m.AvailPhys / 1073741824d);
    }

    private void UpdateMemoryReadout()
    {
        var m = GetMemory();
        long gameRam = 0;
        if (selectedPid > 0) try { using var p = Process.GetProcessById(selectedPid); gameRam = p.WorkingSet64; } catch { }
        memoryReadout.Text = $"System RAM: {m.Used:0.00} GB used / {m.Total:0.00} GB total  •  {m.Available:0.00} GB available\r\nSelected Java working set: {gameRam / 1048576d:0} MB\r\nNote: working set includes Java native memory and mapped pages; it is not the JVM heap size.";
        overviewRam.Text = $"{m.Used:0.0} / {m.Total:0.0} GB";
    }

    private void UpdateSystemInfo()
    {
        var m = GetMemory();
        systemReadout.Text = $"Windows: {Environment.OSVersion}\r\nArchitecture: {RuntimeInformation.OSArchitecture} / {RuntimeInformation.ProcessArchitecture}\r\nLogical processors: {Environment.ProcessorCount}\r\nPhysical memory: {m.Total:0.00} GB (available {m.Available:0.00} GB)\r\nMachine: {Environment.MachineName}\r\n.NET runtime: {Environment.Version}";
    }

    private async Task FlushDnsAsync()
    {
        networkStatus.Text = "Flushing Windows DNS resolver cache…";
        try
        {
            var result = await Task.Run(() => RunCommand("ipconfig.exe", "/flushdns", 8000));
            networkStatus.Text = result.ExitCode == 0 ? "DNS resolver cache flushed successfully. DNS provider and game route were not changed." : "DNS flush failed: " + result.Output;
            RefreshNetworkInfo();
        }
        catch (Exception ex) { networkStatus.Text = "DNS maintenance failed: " + ex.Message; }
    }

    private static (int ExitCode, string Output) RunCommand(string exe, string args, int timeout)
    {
        var psi = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("Could not start " + exe);
        string stdout = p.StandardOutput.ReadToEnd(); string stderr = p.StandardError.ReadToEnd();
        if (!p.WaitForExit(timeout)) { try { p.Kill(); } catch { } throw new TimeoutException(exe + " timed out."); }
        return (p.ExitCode, (stdout + " " + stderr).Trim());
    }

    private async Task TestPingAsync()
    {
        string host = hostInput.Text.Trim(); if (string.IsNullOrWhiteSpace(host)) return;
        networkStatus.Text = $"Testing {host}…";
        try
        {
            var result = await Task.Run(async () =>
            {
                var values = new List<long>(); int lost = 0;
                using var ping = new Ping();
                for (int i = 0; i < 5; i++) { try { var r = await ping.SendPingAsync(host, 1800); if (r.Status == IPStatus.Success) values.Add((long)r.RoundtripTime); else lost++; } catch { lost++; } await Task.Delay(150); }
                return (values, lost);
            });
            if (result.values.Count == 0) networkStatus.Text = $"No ICMP replies from {host}. The host may block ping; this does not prove the game server is offline.";
            else { var sorted = result.values.OrderBy(x => x).ToArray(); double avg = sorted.Average(); double jitter = sorted.Length > 1 ? sorted.Zip(sorted.Skip(1), (a, b) => Math.Abs(b - a)).Average() : 0; networkStatus.Text = $"{host}: avg {avg:0} ms • min {sorted[0]} ms • max {sorted[^1]} ms • jitter approx {jitter:0} ms • packet loss {result.lost * 20}% (5 probes)"; }
        }
        catch (Exception ex) { networkStatus.Text = "Ping test failed: " + ex.Message; }
    }

    private void RefreshNetworkInfo()
    {
        try
        {
            var lines = new List<string>();
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback).Take(5))
            {
                var props = ni.GetIPProperties(); string dns = string.Join(", ", props.DnsAddresses.Select(x => x.ToString()));
                string ips = string.Join(", ", props.UnicastAddresses.Where(x => x.Address.AddressFamily == AddressFamily.InterNetwork).Select(x => x.Address.ToString()));
                lines.Add($"{ni.Name} ({ni.NetworkInterfaceType})  •  IPv4: {ips}  •  DNS: {dns}");
            }
            networkReadout.Text = lines.Count == 0 ? "No active network adapter found." : string.Join("\r\n", lines);
        }
        catch (Exception ex) { networkReadout.Text = ex.Message; }
    }
}
