using KhsDualSound.App.Audio;
using Xunit;

namespace KhsDualSound.Tests;

public class DynamicDriftResamplerTests
{
    [Fact]
    public void Resampler_Converts44100To48000WithoutNaNOrClipping()
    {
        int srcRate = 44100;
        int dstRate = 48000;
        var ring = new FloatRingBuffer(srcRate);
        var resampler = new DynamicDriftResampler(ring, srcRate, dstRate, targetBufferMs: 25);

        // Write 100ms of 440Hz sine wave at 44.1kHz
        int srcFrames = srcRate / 10;
        var input = new float[srcFrames * 2];
        for (int i = 0; i < srcFrames; i++)
        {
            float val = 0.5f * MathF.Sin(2f * MathF.PI * 440f * i / srcRate);
            input[i * 2] = val;
            input[i * 2 + 1] = val;
        }
        ring.Write(input);

        // Read 40ms at 48kHz
        int outFrames = (dstRate * 40) / 1000;
        var output = new float[outFrames * 2];
        resampler.ReadResampled(output);

        Assert.All(output, s => Assert.False(float.IsNaN(s)));
        float peak = output.Max(MathF.Abs);
        Assert.InRange(peak, 0.35f, 0.65f);
        Assert.InRange(resampler.CurrentDriftPpm, -5000.1, 5000.1);
    }
}
