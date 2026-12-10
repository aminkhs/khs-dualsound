using System.Text.Json.Serialization;

namespace KhsDualSound.App.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DeviceKind
{
    Bluetooth,
    WiredHeadphones,
    Speaker,
    Usb,
    Hdmi,
    Virtual,
    Other
}

public sealed class AudioDeviceInfo
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public DeviceKind Kind { get; init; } = DeviceKind.Other;
    public int SampleRate { get; init; } = 48000;
    public int Channels { get; init; } = 2;
    public bool IsDefault { get; init; }
    public bool IsVirtual { get; init; }
    public bool IsVirtualHubCandidate { get; init; }
    public bool IsBluetooth { get; init; }
    public string? PairedCaptureDeviceId { get; init; }
    public bool UseLoopbackCapture { get; init; }
    public bool IsVbCable { get; init; }
}
