using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace KhsDualSound.App.Audio;

/// <summary>
/// Per-output WASAPI shared event-driven playback pipeline:
/// RingBuffer -> DynamicDriftResampler -> SyncTest pulse -> DelayLine -> Volume/Mute/SoftLimiter -> ChannelMap -> Peak/RMS meter.
/// </summary>
public sealed class OutputPipeline : ISampleProvider, IDisposable
{
    private readonly MMDevice _device;
    private readonly WasapiOut _wasapiOut;
    private readonly FloatRingBuffer _ringBuffer;
    private readonly DynamicDriftResampler _resampler;
    private readonly DelayLine _delayLine;
    private readonly SyncTestGenerator _syncGenerator;
    private readonly bool _isChannelA;

    private float[] _stereoScratch = new float[4096];

    private volatile float _targetGain = 1.0f;
    private volatile bool _muted;
    private float _smoothedGain = 1.0f;

    private volatile float _peakLevel;
    private volatile float _rmsLevel;
    private volatile bool _disposed;

    public string DeviceId { get; }
    public string DeviceName { get; }
    public int OutputSampleRate { get; }
    public int OutputChannels { get; }
    public int SourceSampleRate { get; }
    public WaveFormat WaveFormat { get; }

    public float PeakLevel => _peakLevel;
    public float RmsLevel => _rmsLevel;
    public double DriftPpm => _resampler.CurrentDriftPpm;
    public int DelayMs => _delayLine.DelayMs;

    public OutputPipeline(
        MMDevice device,
        int sourceSampleRate,
        int bufferMs,
        int initialVolumePercent,
        bool initialMuted,
        int initialDelayMs,
        SyncTestGenerator syncGenerator,
        bool isChannelA)
    {
        _device = device ?? throw new ArgumentNullException(nameof(device));
        _syncGenerator = syncGenerator ?? throw new ArgumentNullException(nameof(syncGenerator));
        _isChannelA = isChannelA;

        DeviceId = device.ID;
        DeviceName = device.FriendlyName;
        SourceSampleRate = sourceSampleRate;

        var mixFormat = device.AudioClient.MixFormat;
        OutputSampleRate = mixFormat.SampleRate;
        OutputChannels = Math.Max(1, mixFormat.Channels);
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(OutputSampleRate, OutputChannels);

        // Ring buffer holds ~500ms of source audio for generous headroom
        int ringFrames = Math.Max(4096, sourceSampleRate / 2);
        _ringBuffer = new FloatRingBuffer(ringFrames);

        int targetBufferMs = Math.Max((int)Math.Round(bufferMs * 1.5), 25);
        _resampler = new DynamicDriftResampler(_ringBuffer, sourceSampleRate, OutputSampleRate, targetBufferMs);
        _delayLine = new DelayLine(OutputSampleRate, initialDelayMs);

        SetVolumePercent(initialVolumePercent);
        SetMuted(initialMuted);
        _smoothedGain = _muted ? 0f : _targetGain;

        _wasapiOut = new WasapiOut(device, AudioClientShareMode.Shared, useEventSync: true, latency: Math.Clamp(bufferMs, 10, 60));
        _wasapiOut.Init(this);
    }

    public void Start()
    {
        if (_disposed) return;
        _wasapiOut.Play();
    }

    public void EnqueueStereoFloat(ReadOnlySpan<float> stereoInterleaved)
    {
        if (_disposed) return;
        _ringBuffer.Write(stereoInterleaved);
    }

    public void SetVolumePercent(int volumePercent)
    {
        int clamped = Math.Clamp(volumePercent, 0, 120);
        _targetGain = clamped / 100f;
    }

    public void SetMuted(bool muted)
    {
        _muted = muted;
    }

    public void SetDelayMs(int delayMs)
    {
        _delayLine.SetDelayMs(delayMs);
    }

    public int Read(float[] buffer, int offset, int count)
    {
        if (_disposed)
        {
            Array.Clear(buffer, offset, count);
            return count;
        }

        int frames = count / OutputChannels;
        int usableCount = frames * OutputChannels;
        if (frames <= 0)
            return 0;

        int stereoCount = frames * 2;
        if (_stereoScratch.Length < stereoCount)
            _stereoScratch = new float[stereoCount];

        Span<float> stereoSpan = _stereoScratch.AsSpan(0, stereoCount);

        // 1. Pull resampled & drift-compensated stereo frames
        _resampler.ReadResampled(stereoSpan);

        // 2. Mix sync test pulse (before delay line so delay difference is audible!)
        _syncGenerator.MixInto(_isChannelA, OutputSampleRate, stereoSpan);

        // 3. Apply click-free stereo delay
        _delayLine.Process(stereoSpan);

        // 4. Smooth gain + mute + soft limiter + Peak/RMS calculation
        float desiredGain = _muted ? 0f : _targetGain;
        float gain = _smoothedGain;
        const float smoothingCoeff = 0.015f;

        float peak = 0f;
        double sumSquares = 0.0;

        for (int i = 0; i < stereoSpan.Length; i += 2)
        {
            gain += (desiredGain - gain) * smoothingCoeff;
            if (MathF.Abs(desiredGain - gain) < 1e-5f)
                gain = desiredGain;

            float l = SoftLimit(stereoSpan[i] * gain);
            float r = SoftLimit(stereoSpan[i + 1] * gain);

            stereoSpan[i] = l;
            stereoSpan[i + 1] = r;

            float absL = MathF.Abs(l);
            float absR = MathF.Abs(r);
            if (absL > peak) peak = absL;
            if (absR > peak) peak = absR;
            sumSquares += (l * l) + (r * r);
        }

        _smoothedGain = gain;
        _peakLevel = Math.Clamp(peak, 0f, 1f);
        _rmsLevel = Math.Clamp((float)Math.Sqrt(sumSquares / Math.Max(1, stereoSpan.Length)), 0f, 1f);

        // 5. Map processed stereo into endpoint's exact channel count (Mono, Stereo, or Multi-channel)
        MapStereoToChannels(stereoSpan, buffer.AsSpan(offset, usableCount), OutputChannels);

        return usableCount;
    }

    public static void MapStereoToChannels(ReadOnlySpan<float> stereoInterleaved, Span<float> dest, int outputChannels)
    {
        int frames = stereoInterleaved.Length / 2;
        if (outputChannels <= 1)
        {
            for (int f = 0; f < frames; f++)
            {
                dest[f] = 0.5f * (stereoInterleaved[f * 2] + stereoInterleaved[f * 2 + 1]);
            }
            return;
        }

        if (outputChannels == 2)
        {
            stereoInterleaved.CopyTo(dest);
            return;
        }

        dest.Clear();
        for (int f = 0; f < frames; f++)
        {
            int dstBase = f * outputChannels;
            dest[dstBase] = stereoInterleaved[f * 2];
            dest[dstBase + 1] = stereoInterleaved[f * 2 + 1];
        }
    }

    private static float SoftLimit(float x)
    {
        float abs = MathF.Abs(x);
        if (abs <= 0.92f)
            return x;

        float sign = MathF.Sign(x);
        float excess = abs - 0.92f;
        return sign * (0.92f + 0.08f * MathF.Tanh(excess / 0.08f));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            _wasapiOut.Stop();
        }
        catch
        {
        }
        try
        {
            _wasapiOut.Dispose();
        }
        catch
        {
        }
        try
        {
            _device.Dispose();
        }
        catch
        {
        }
    }
}
