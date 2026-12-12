using System.Text.Json;

namespace FrameRush;

internal sealed class AudioMixerSettings
{
    public bool DesktopAudioEnabled { get; set; } = true;
    public int DesktopVolume { get; set; } = 100;
    public int MasterVolume { get; set; } = 100;
    public List<MicrophoneChannel> Microphones { get; set; } = new();
}

internal sealed class MicrophoneChannel
{
    public string DeviceName { get; set; } = "";
    public string DisplayName { get; set; } = "Microphone";
    public int Volume { get; set; } = 100;
    public bool Enabled { get; set; } = true;
}
