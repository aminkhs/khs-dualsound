using System.Text.Json.Serialization;

namespace KhsDualSound.App.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RoutingMode
{
    VirtualHub,
    LoopbackMirror
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ThemeMode
{
    Light,
    Dark,
    System
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ChannelConnectionState
{
    Idle,
    Connected,
    Reconnecting,
    Error
}

public sealed class OutputConfig
{
    public string? DeviceId { get; set; }
    public int VolumePercent { get; set; } = 100;
    public bool Muted { get; set; }
    public int DelayMs { get; set; }
}

public sealed class OutputRuntimeState
{
    public string? DeviceId { get; set; }
    public string? DeviceName { get; set; }
    public int VolumePercent { get; set; } = 100;
    public bool Muted { get; set; }
    public int DelayMs { get; set; }
    public int SampleRate { get; set; }
    public ChannelConnectionState ConnectionState { get; set; } = ChannelConnectionState.Idle;
    public bool VolumeControllable { get; set; } = true;
    public bool DelayControllable { get; set; } = true;
    public double DriftPpm { get; set; }
}

public sealed class AudioPreset
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public string? OutputADeviceId { get; set; }
    public string? OutputBDeviceId { get; set; }
    public int OutputAVolume { get; set; } = 100;
    public int OutputBVolume { get; set; } = 100;
    public int OutputADelayMs { get; set; }
    public int OutputBDelayMs { get; set; }
    public bool IsBuiltIn { get; set; }
}

public sealed class AppSettings
{
    public RoutingMode Mode { get; set; } = RoutingMode.LoopbackMirror;
    public string? VirtualDeviceId { get; set; }
    public OutputConfig OutputA { get; set; } = new();
    public OutputConfig OutputB { get; set; } = new();
    public int BufferMs { get; set; } = 20;
    public ThemeMode Theme { get; set; } = ThemeMode.Light;
    public bool StartWithWindows { get; set; }
    public bool GlobalHotkeyEnabled { get; set; } = true;
    public string GlobalHotkey { get; set; } = "Ctrl+Alt+D";
    public string? DeviceId { get; set; }
    public string? DeviceName { get; set; }
    public string SyncTransport { get; set; } = "wifi";
    public int SyncOffsetMs { get; set; }
    public List<AudioPreset> Presets { get; set; } = new();
}

public sealed class RecoveryState
{
    public string PreviousDefaultDeviceId { get; set; } = string.Empty;
    public string PreviousDefaultDeviceName { get; set; } = string.Empty;
    public string VirtualDeviceId { get; set; } = string.Empty;
    public DateTimeOffset SavedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class EngineSnapshot
{
    public bool IsRunning { get; init; }
    public RoutingMode Mode { get; init; }
    public int CaptureSampleRate { get; init; }
    public int BufferMs { get; init; }
    public string StatusText { get; init; } = "متوقف";
    public string? ActiveVirtualDeviceId { get; init; }
    public bool VirtualDriverAvailable { get; init; }
    public bool VbCableAvailable { get; init; }
    public RecoveryState? PendingRecovery { get; init; }
    public OutputRuntimeState OutputA { get; init; } = new();
    public OutputRuntimeState OutputB { get; init; } = new();
    public List<AudioDeviceInfo> Devices { get; init; } = new();
    public List<AudioDeviceInfo> VirtualDevices { get; init; } = new();
    public AppSettings Settings { get; init; } = new();
}

public sealed class LevelMeterPayload
{
    public float PeakA { get; init; }
    public float RmsA { get; init; }
    public float PeakB { get; init; }
    public float RmsB { get; init; }
    public double DriftPpmA { get; init; }
    public double DriftPpmB { get; init; }
}

public sealed class ToastMessage
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Kind { get; init; } = "info"; // info | success | warning | error
    public string Title { get; init; } = string.Empty;
    public string? Detail { get; init; }
}
