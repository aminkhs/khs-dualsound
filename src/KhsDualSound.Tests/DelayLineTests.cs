using KhsDualSound.App.Audio;
using Xunit;

namespace KhsDualSound.Tests;

public class DelayLineTests
{
    [Fact]
    public void DelayLine_DelaysImpulseByConfiguredMilliseconds()
    {
        int sampleRate = 1000; // 1 frame == 1 ms for exact verification
        var delay = new DelayLine(sampleRate, initialDelayMs: 50);

        float[] buffer = new float[200 * 2];
        buffer[0] = 1.0f;
        buffer[1] = -1.0f;

        delay.Process(buffer);

        // First 49 frames must be silent
        for (int i = 0; i < 50; i++)
        {
            Assert.Equal(0f, buffer[i * 2]);
            Assert.Equal(0f, buffer[i * 2 + 1]);
        }

        // Frame 50 carries the delayed impulse
        Assert.Equal(1.0f, buffer[50 * 2]);
        Assert.Equal(-1.0f, buffer[50 * 2 + 1]);
    }

    [Fact]
    public void DelayLine_ClampsToMax500Ms()
    {
        var delay = new DelayLine(48000, 900);
        Assert.Equal(500, delay.DelayMs);

        delay.SetDelayMs(-25);
        Assert.Equal(0, delay.DelayMs);
    }

    [Fact]
    public void DelayLine_DynamicChangeCrossfadesSmoothly()
    {
        int sampleRate = 48000;
        var delay = new DelayLine(sampleRate, 0);

        // Feed steady DC signal, switch delay mid-stream
        float[] block1 = Enumerable.Repeat(0.5f, 480 * 2).ToArray();
        delay.Process(block1);

        delay.SetDelayMs(100);
        float[] block2 = Enumerable.Repeat(0.5f, 480 * 2).ToArray();
        delay.Process(block2);

        Assert.All(block2, s => Assert.InRange(s, 0f, 0.5001f));
    }
}
