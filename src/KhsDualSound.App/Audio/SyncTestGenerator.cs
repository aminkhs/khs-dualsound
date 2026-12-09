namespace KhsDualSound.App.Audio;

/// <summary>
/// Generates a clean 25ms Hanning-windowed 1kHz sync pulse shared across both outputs
/// so the user can align wired + Bluetooth delay accurately by ear.
/// </summary>
public sealed class SyncTestGenerator
{
    private const float PulseFrequencyHz = 1000f;
    private const float PulseAmplitude = 0.35f;
    private const int PulseDurationMs = 25;

    private long _triggerVersion;
    private long _cursorVersionA;
    private int _sampleCursorA;
    private long _cursorVersionB;
    private int _sampleCursorB;

    public void Trigger()
    {
        Interlocked.Increment(ref _triggerVersion);
    }

    public void MixInto(bool isChannelA, int sampleRate, Span<float> stereoInterleaved)
    {
        long version = Interlocked.Read(ref _triggerVersion);
        if (version == 0)
            return;

        int totalPulseSamples = Math.Max(1, (int)Math.Round(sampleRate * (PulseDurationMs / 1000.0)));
        int frames = stereoInterleaved.Length / 2;

        ref long localVersion = ref (isChannelA ? ref _cursorVersionA : ref _cursorVersionB);
        ref int localCursor = ref (isChannelA ? ref _sampleCursorA : ref _sampleCursorB);

        if (localVersion != version)
        {
            localVersion = version;
            localCursor = 0;
        }

        if (localCursor >= totalPulseSamples)
            return;

        for (int i = 0; i < frames && localCursor < totalPulseSamples; i++)
        {
            float n = localCursor;
            float window = 0.5f * (1f - MathF.Cos(2f * MathF.PI * n / (totalPulseSamples - 1)));
            float tone = MathF.Sin(2f * MathF.PI * PulseFrequencyHz * (n / sampleRate));
            float sample = PulseAmplitude * window * tone;

            int idx = i * 2;
            stereoInterleaved[idx] += sample;
            stereoInterleaved[idx + 1] += sample;
            localCursor++;
        }
    }

    /// <summary>
    /// Creates a standalone stereo float buffer of the sync pulse for direct LoopbackMirror playback on Output A.
    /// </summary>
    public static float[] CreateStandalonePulseBuffer(int sampleRate)
    {
        int totalSamples = Math.Max(1, (int)Math.Round(sampleRate * (PulseDurationMs / 1000.0)));
        // Pad with 100ms tail silence so WasapiOut drains cleanly
        int tailSamples = sampleRate / 10;
        var buffer = new float[(totalSamples + tailSamples) * 2];

        for (int i = 0; i < totalSamples; i++)
        {
            float window = 0.5f * (1f - MathF.Cos(2f * MathF.PI * i / Math.Max(1, totalSamples - 1)));
            float tone = MathF.Sin(2f * MathF.PI * PulseFrequencyHz * (i / (float)sampleRate));
            float sample = PulseAmplitude * window * tone;
            buffer[i * 2] = sample;
            buffer[i * 2 + 1] = sample;
        }

        return buffer;
    }
}
