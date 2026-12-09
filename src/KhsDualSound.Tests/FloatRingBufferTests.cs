using KhsDualSound.App.Audio;
using Xunit;

namespace KhsDualSound.Tests;

public class FloatRingBufferTests
{
    [Fact]
    public void WriteAndRead_PreservesStereoSamples()
    {
        var ring = new FloatRingBuffer(16);
        float[] input = [0.1f, -0.1f, 0.2f, -0.2f, 0.3f, -0.3f, 0.4f, -0.4f];
        ring.Write(input);

        Assert.Equal(4, ring.BufferedFrames);

        float[] output = new float[8];
        int framesRead = ring.Read(output);

        Assert.Equal(4, framesRead);
        Assert.Equal(0, ring.BufferedFrames);
        Assert.Equal(input, output);
    }

    [Fact]
    public void Overflow_KeepsLatestFramesAndIncrementsOverflowCount()
    {
        var ring = new FloatRingBuffer(4);
        // Write 6 frames into capacity 4 -> oldest 2 frames dropped
        float[] input =
        [
            1f, 1f,
            2f, 2f,
            3f, 3f,
            4f, 4f,
            5f, 5f,
            6f, 6f
        ];
        ring.Write(input);

        Assert.Equal(4, ring.BufferedFrames);
        Assert.True(ring.OverflowCount > 0);

        float[] output = new float[8];
        ring.Read(output);
        Assert.Equal(3f, output[0]);
        Assert.Equal(6f, output[6]);
    }

    [Fact]
    public void Underrun_SmoothlyDecaysTowardsZeroWithoutNaN()
    {
        var ring = new FloatRingBuffer(8);
        ring.Write([0.8f, -0.8f]);

        float[] output = new float[16];
        int read = ring.Read(output);

        Assert.Equal(1, read);
        Assert.Equal(1, ring.UnderrunCount);
        Assert.True(MathF.Abs(output[2]) < 0.8f);
        Assert.True(MathF.Abs(output[14]) < MathF.Abs(output[2]));
        Assert.All(output, s => Assert.False(float.IsNaN(s)));
    }
}
