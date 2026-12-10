using System.Text.Json.Serialization;

namespace KhsDualSound.App.Sync;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SyncRole
{
    Idle,
    Host,
    Guest
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SyncContentMode
{
    Track,
    LiveSystemAudio
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SyncTransportMode
{
    Wifi,
    Bluetooth
}

public sealed class RadarPeer
{
    public string DeviceId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Platform { get; set; } = "android"; // windows | android
    public string Role { get; set; } = "idle";        // host | guest | idle
    public string Mode { get; set; } = "idle";        // track | live | idle
    public string Transport { get; set; } = "wifi";   // wifi | bluetooth
    public string Address { get; set; } = string.Empty; // IP or Bluetooth MAC
    public int TcpPort { get; set; } = SyncProtocol.ControlTcpPort;
    public int HttpPort { get; set; } = SyncProtocol.TrackHttpPort;
    public int UdpPort { get; set; } = SyncProtocol.LiveUdpPort;
    public string? TrackTitle { get; set; }
    public bool IsPlaying { get; set; }
    public long LastSeenUtcMs { get; set; }
}

public sealed class ConnectedGuestInfo
{
    public string DeviceId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Platform { get; set; } = "android";
    public string Transport { get; set; } = "wifi";
    public int RttMs { get; set; }
}

public sealed class SyncTrackInfo
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public long DurationMs { get; set; }
    public long SizeBytes { get; set; }
    public string Mime { get; set; } = "audio/mpeg";
    public string HttpPath { get; set; } = "/track";
}

public sealed class SyncSnapshot
{
    public string DeviceId { get; init; } = string.Empty;
    public string DeviceName { get; init; } = string.Empty;
    public SyncTransportMode Transport { get; init; } = SyncTransportMode.Wifi;
    public SyncRole Role { get; init; } = SyncRole.Idle;
    public SyncContentMode ContentMode { get; init; } = SyncContentMode.Track;
    public bool IsPlaying { get; init; }
    public long PositionMs { get; init; }
    public int SyncOffsetMs { get; init; }
    public int GuestVolumePercent { get; init; } = 100;
    public bool GuestMuted { get; init; }
    public int RttMs { get; init; }
    public long ClockOffsetMs { get; init; }
    public bool BluetoothAvailable { get; init; }
    public List<string> LocalIps { get; init; } = new();
    public SyncTrackInfo? CurrentTrack { get; init; }
    public string? ConnectedHostName { get; init; }
    public string? ConnectedHostPlatform { get; init; }
    public string? ConnectedHostTransport { get; init; }
    public List<RadarPeer> RadarPeers { get; init; } = new();
    public List<ConnectedGuestInfo> Guests { get; init; } = new();
}
