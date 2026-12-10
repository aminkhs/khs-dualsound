using System.Text.Json;
using KhsDualSound.App.Sync;
using Xunit;

namespace KhsDualSound.Tests;

public class SyncProtocolTests
{
    [Fact]
    public void DeviceAliasGenerator_GeneratesNonEmptyPersianName()
    {
        string alias1 = DeviceAliasGenerator.Generate("seed-abc");
        string alias2 = DeviceAliasGenerator.Generate("seed-abc");

        Assert.False(string.IsNullOrWhiteSpace(alias1));
        Assert.Equal(alias1, alias2);
        Assert.Contains(" ", alias1);
    }

    [Fact]
    public void ComputeClockSync_CalculatesRttAndOffset()
    {
        // Guest clock is 500ms behind server clock; network latency is 10ms each way
        long t1 = 1000;
        long t2 = 1510;
        long t3 = 1512;
        long t4 = 1022;

        var (rtt, offset) = SyncProtocol.ComputeClockSync(t1, t2, t3, t4);

        Assert.Equal(20, rtt);
        Assert.Equal(500, offset);
    }

    [Fact]
    public void PackAndUnpackLivePacket_RoundTripsStereoPcm16()
    {
        float[] stereo = new float[SyncProtocol.LiveFramesPerPacket * 2];
        stereo[0] = 0.5f;
        stereo[1] = -0.5f;
        stereo[10] = 0.25f;
        stereo[11] = -0.25f;

        byte[] packet = SyncProtocol.PackLivePacket(42, 123456789L, stereo);

        Assert.Equal(SyncProtocol.LivePacketBytes, packet.Length);

        bool ok = SyncProtocol.TryUnpackLivePacket(
            packet,
            out uint seq,
            out long ts,
            out ushort rate,
            out ushort channels,
            out byte[] pcm);

        Assert.True(ok);
        Assert.Equal(42u, seq);
        Assert.Equal(123456789L, ts);
        Assert.Equal((ushort)48000, rate);
        Assert.Equal((ushort)2, channels);
        Assert.Equal(SyncProtocol.LivePayloadBytes, pcm.Length);
    }

    [Fact]
    public void SyncControlMessage_SerializesAndDeserializesCleanly()
    {
        var msg = new SyncControlMessage
        {
            Type = "play_at",
            PositionMs = 12345,
            ServerTimeMs = 9876543210L
        };

        string line = SyncProtocol.SerializeLine(msg).Trim();
        var decoded = JsonSerializer.Deserialize<SyncControlMessage>(line, SyncProtocol.JsonOptions);

        Assert.NotNull(decoded);
        Assert.Equal("play_at", decoded!.Type);
        Assert.Equal(12345L, decoded.PositionMs);
        Assert.Equal(9876543210L, decoded.ServerTimeMs);
    }
}
