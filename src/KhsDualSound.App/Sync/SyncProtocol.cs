using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace KhsDualSound.App.Sync;

public static class SyncProtocol
{
    public const string ProtocolId = "khs-sync-v1";
    public const int DiscoveryUdpPort = 48620;
    public const int ControlTcpPort = 48621;
    public const int TrackHttpPort = 48622;
    public const int LiveUdpPort = 48623;

    public static readonly Guid BluetoothServiceUuid = new("7D9E4A21-3C45-4C91-9B42-8872E5A9E412");
    public const string BluetoothServiceName = "KHS DualSound Sync";

    public const int LiveSampleRate = 48000;
    public const int LiveChannels = 2;
    public const int LiveFrameMs = 5;
    public const int LiveFramesPerPacket = 240; // 5ms @ 48kHz
    public const int LiveHeaderBytes = 20;
    public const int LivePayloadBytes = LiveFramesPerPacket * LiveChannels * 2; // 960 bytes
    public const int LivePacketBytes = LiveHeaderBytes + LivePayloadBytes;     // 980 bytes

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static long NowUnixMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    public static (long RttMs, long ClockOffsetMs) ComputeClockSync(long t1, long t2, long t3, long t4)
    {
        long rtt = Math.Max(0, (t4 - t1) - (t3 - t2));
        long offset = ((t2 - t1) + (t3 - t4)) / 2;
        return (rtt, offset);
    }

    public static byte[] PackLivePacket(uint seq, long serverTimestampMs, ReadOnlySpan<float> stereoFloatInterleaved, int sampleRate = LiveSampleRate, int channels = LiveChannels)
    {
        int frames = Math.Min(LiveFramesPerPacket, stereoFloatInterleaved.Length / 2);
        var buf = new byte[LiveHeaderBytes + (frames * channels * 2)];
        Span<byte> span = buf;

        span[0] = (byte)'K';
        span[1] = (byte)'H';
        span[2] = (byte)'S';
        span[3] = (byte)'A';
        BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(4, 4), seq);
        BinaryPrimitives.WriteInt64LittleEndian(span.Slice(8, 8), serverTimestampMs);
        BinaryPrimitives.WriteUInt16LittleEndian(span.Slice(16, 2), (ushort)sampleRate);
        BinaryPrimitives.WriteUInt16LittleEndian(span.Slice(18, 2), (ushort)channels);

        int outOffset = LiveHeaderBytes;
        for (int i = 0; i < frames * 2; i++)
        {
            float clamped = Math.Clamp(stereoFloatInterleaved[i], -1f, 1f);
            short pcm = (short)Math.Round(clamped * 32767f);
            BinaryPrimitives.WriteInt16LittleEndian(span.Slice(outOffset, 2), pcm);
            outOffset += 2;
        }

        return buf;
    }

    public static bool TryUnpackLivePacket(
        ReadOnlySpan<byte> packet,
        out uint seq,
        out long serverTimestampMs,
        out ushort sampleRate,
        out ushort channels,
        out byte[] pcm16Bytes)
    {
        seq = 0;
        serverTimestampMs = 0;
        sampleRate = 0;
        channels = 0;
        pcm16Bytes = Array.Empty<byte>();

        if (packet.Length < LiveHeaderBytes)
            return false;

        if (packet[0] != (byte)'K' || packet[1] != (byte)'H' || packet[2] != (byte)'S' || packet[3] != (byte)'A')
            return false;

        seq = BinaryPrimitives.ReadUInt32LittleEndian(packet.Slice(4, 4));
        serverTimestampMs = BinaryPrimitives.ReadInt64LittleEndian(packet.Slice(8, 8));
        sampleRate = BinaryPrimitives.ReadUInt16LittleEndian(packet.Slice(16, 2));
        channels = BinaryPrimitives.ReadUInt16LittleEndian(packet.Slice(18, 2));

        int payloadLen = packet.Length - LiveHeaderBytes;
        if (payloadLen <= 0 || (payloadLen % 2) != 0)
            return false;

        pcm16Bytes = packet.Slice(LiveHeaderBytes).ToArray();
        return true;
    }

    public static string SerializeLine<T>(T obj) => JsonSerializer.Serialize(obj, JsonOptions) + "\n";

    public static byte[] SerializeLineBytes<T>(T obj) => Encoding.UTF8.GetBytes(SerializeLine(obj));
}

public sealed class RadarBeaconMessage
{
    public string Proto { get; set; } = SyncProtocol.ProtocolId;
    public string DeviceId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Platform { get; set; } = "windows";
    public string Role { get; set; } = "idle";
    public string Mode { get; set; } = "idle";
    public int TcpPort { get; set; } = SyncProtocol.ControlTcpPort;
    public int HttpPort { get; set; } = SyncProtocol.TrackHttpPort;
    public int UdpPort { get; set; } = SyncProtocol.LiveUdpPort;
    public string? TrackTitle { get; set; }
    public bool IsPlaying { get; set; }
}

public sealed class SyncControlMessage
{
    public string Type { get; set; } = string.Empty;
    public string? DeviceId { get; set; }
    public string? Name { get; set; }
    public string? Platform { get; set; }
    public string? Transport { get; set; }
    public int? UdpListenPort { get; set; }

    public string? HostId { get; set; }
    public string? HostName { get; set; }
    public string? HostPlatform { get; set; }
    public int? HttpPort { get; set; }
    public string? Mode { get; set; }
    public SyncTrackInfo? Track { get; set; }
    public SyncStatePayload? State { get; set; }

    public int? Seq { get; set; }
    public long? T1 { get; set; }
    public long? T2 { get; set; }
    public long? T3 { get; set; }

    public long? PositionMs { get; set; }
    public long? ServerTimeMs { get; set; }

    public int? SampleRate { get; set; }
    public int? Channels { get; set; }
    public int? FrameMs { get; set; }

    public string? TrackId { get; set; }
    public long? Offset { get; set; }
    public bool? Eof { get; set; }
    public string? Data { get; set; }

    public List<ConnectedGuestInfo>? List { get; set; }
}

public sealed class SyncStatePayload
{
    public bool IsPlaying { get; set; }
    public long PositionMs { get; set; }
    public long ServerTimeMs { get; set; }
}
