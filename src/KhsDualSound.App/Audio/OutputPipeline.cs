using System.Runtime.InteropServices;
using KhsDualSound.App.Services;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace KhsDualSound.App.Audio;

/// <summary>
/// Per-output playback pipeline with 4-stage Bluetooth/WASAPI resilience:
/// WASAPI Event-Driven -> WASAPI Timer -> WASAPI High-Latency -> WaveOutEvent (MME software mixer).
/// </summary>
public sealed class OutputPipeline : ISampleProvider, IDisposable
{
    private const int AudclntEDeviceInvalidated = unchecked((int)0x88890004);
    private const int AudclntEUnsupportedFormat = unchecked((int)0x88890008);
    private const int AudclntEDeviceInUse = unchecked((int)0x8889000A);

    private readonly FloatRingBuffer _ringBuffer;
    private readonly SyncTestGenerator _syncGenerator;
    private readonly bool _isChannelA;
    private readonly int _targetBufferMs;

    private IWavePlayer _wavePlayer = null!;
    private MMDevice? _activeWasapiDevice;
    private DynamicDriftResampler _resampler = null!;
    private DelayLine _delayLine = null!;

    private float[] _stereoScratch = new float[4096];

    private volatile float _targetGain = 1.0f;
    private volatile bool _muted;
    private float _smoothedGain = 1.0f;

    private volatile float _peakLevel;
    private volatile float _rmsLevel;
    private volatile bool _disposed;

    public string DeviceId { get; }
    public string DeviceName { get; }
    public int OutputSampleRate { get; private set; }
    public int OutputChannels { get; private set; }
    public int SourceSampleRate { get; }
    public WaveFormat WaveFormat { get; private set; } = null!;
    public string ActiveBackend { get; private set; } = "WASAPI-Event";

    public float PeakLevel => _peakLevel;
    public float RmsLevel => _rmsLevel;
    public double DriftPpm => _resampler.CurrentDriftPpm;
    public int DelayMs => _delayLine.DelayMs;

    public OutputPipeline(
        Func<MMDevice?> deviceFactory,
        string deviceId,
        string deviceName,
        bool isBluetooth,
        int sourceSampleRate,
        int bufferMs,
        int initialVolumePercent,
        bool initialMuted,
        int initialDelayMs,
        SyncTestGenerator syncGenerator,
        bool isChannelA)
    {
        if (deviceFactory == null) throw new ArgumentNullException(nameof(deviceFactory));
        _syncGenerator = syncGenerator ?? throw new ArgumentNullException(nameof(syncGenerator));
        _isChannelA = isChannelA;

        DeviceId = deviceId;
        DeviceName = deviceName;
        SourceSampleRate = sourceSampleRate;

        int ringFrames = Math.Max(4096, sourceSampleRate / 2);
        _ringBuffer = new FloatRingBuffer(ringFrames);
        _targetBufferMs = Math.Max((int)Math.Round(bufferMs * 1.5), 25);

        SetVolumePercent(initialVolumePercent);
        SetMuted(initialMuted);
        _smoothedGain = _muted ? 0f : _targetGain;

        // Probe target MixFormat on a short-lived handle, then immediately release it
        int probedRate = 48000;
        int probedChannels = 2;
        using (var probe = deviceFactory())
        {
            if (probe == null)
                throw new InvalidOperationException($"دستگاه «{deviceName}» در دسترس نیست.");
            try
            {
                using var client = probe.AudioClient;
                var mix = client.MixFormat;
                probedRate = mix.SampleRate;
                probedChannels = Math.Max(1, mix.Channels);
            }
            catch
            {
                // Fall back to 48kHz stereo
            }
        }

        ConfigureDspForFormat(probedRate, probedChannels, initialDelayMs);
        InitializePlayerWithFallback(deviceFactory, deviceName, isBluetooth, bufferMs, initialDelayMs);
    }

    private void ConfigureDspForFormat(int sampleRate, int channels, int delayMs)
    {
        OutputSampleRate = sampleRate;
        OutputChannels = Math.Max(1, channels);
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(OutputSampleRate, OutputChannels);
        _resampler = new DynamicDriftResampler(_ringBuffer, SourceSampleRate, OutputSampleRate, _targetBufferMs);
        _delayLine = new DelayLine(OutputSampleRate, delayMs);
    }

    private void InitializePlayerWithFallback(
        Func<MMDevice?> deviceFactory,
        string deviceName,
        bool isBluetooth,
        int bufferMs,
        int initialDelayMs)
    {
        Exception? lastException = null;

        int eventLatency = isBluetooth ? Math.Max(bufferMs, 60) : Math.Clamp(bufferMs, 10, 60);
        int timerLatency1 = isBluetooth ? Math.Max(bufferMs, 80) : Math.Max(bufferMs, 40);

        var attempts = new (bool UseEventSync, int LatencyMs, int DelayBeforeMs, string Label)[]
        {
            (true, eventLatency, 0, "WASAPI-Event"),
            (false, timerLatency1, 120, "WASAPI-Timer"),
            (false, 120, 200, "WASAPI-Timer-120ms")
        };

        foreach (var attempt in attempts)
        {
            if (attempt.DelayBeforeMs > 0)
                Thread.Sleep(attempt.DelayBeforeMs);

            MMDevice? dev = null;
            WasapiOut? wasapi = null;
            try
            {
                dev = deviceFactory();
                if (dev == null)
                    throw new InvalidOperationException($"دستگاه «{deviceName}» قطع شده یا غیرفعال است.");

                wasapi = new WasapiOut(dev, AudioClientShareMode.Shared, useEventSync: attempt.UseEventSync, latency: attempt.LatencyMs);
                wasapi.Init(this);

                _activeWasapiDevice = dev;
                _wavePlayer = wasapi;
                ActiveBackend = attempt.Label;
                AppLogger.Info($"OutputPipeline({deviceName}) initialized using {attempt.Label} ({OutputSampleRate}Hz, {OutputChannels}ch, {attempt.LatencyMs}ms).");
                return;
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException)
            {
                lastException = ex;
                AppLogger.Error($"OutputPipeline({deviceName}) {attempt.Label} failed: {ex.Message}");
                try { wasapi?.Dispose(); } catch { }
                try { dev?.Dispose(); } catch { }
            }
        }

        // Stage 4: Windows MME Software Mixer fallback (WaveOutEvent)
        int? waveOutNumber = DeviceManager.TryFindWaveOutDeviceNumber(deviceName);
        if (waveOutNumber.HasValue)
        {
            WaveOutEvent? waveOut = null;
            try
            {
                ConfigureDspForFormat(48000, 2, initialDelayMs);
                waveOut = new WaveOutEvent
                {
                    DeviceNumber = waveOutNumber.Value,
                    DesiredLatency = 100,
                    NumberOfBuffers = 3
                };
                waveOut.Init(this);

                _activeWasapiDevice = null;
                _wavePlayer = waveOut;
                ActiveBackend = "WaveOut-MME";
                AppLogger.Info($"OutputPipeline({deviceName}) initialized using WaveOut-MME fallback (Device #{waveOutNumber.Value}, 48000Hz, 2ch).");
                return;
            }
            catch (Exception ex)
            {
                lastException = ex;
                AppLogger.Error($"OutputPipeline({deviceName}) WaveOut-MME fallback failed: {ex.Message}");
                try { waveOut?.Dispose(); } catch { }
            }
        }

        throw new InvalidOperationException(
            FormatAudioException(deviceName, lastException ?? new InvalidOperationException("راه‌اندازی خروجی صدا ناموفق بود.")),
            lastException);
    }

    public static string FormatAudioException(string deviceName, Exception ex)
    {
        int hr = ex.HResult;
        string msg = ex.Message ?? string.Empty;

        if (hr == AudclntEDeviceInUse || msg.Contains("8889000A", StringComparison.OrdinalIgnoreCase))
        {
            return $"دستگاه «{deviceName}» در حال حاضر توسط برنامه یا درایور بلوتوث اشغال شده است (0x8889000A). در Sound Settings ویندوز تیک Exclusive Mode این دستگاه را بردارید؛ اگر هر دو خروجی بلوتوث هستند، کارت بلوتوث سیستم همزمان اجازه دو استریم A2DP باکیفیت را نمی‌دهد (برای دو بلوتوث همزمان به LE Audio یا یک دانگل بلوتوث دوم نیاز است).";
        }

        if (hr == AudclntEDeviceInvalidated || msg.Contains("88890004", StringComparison.OrdinalIgnoreCase))
        {
            return $"اتصال دستگاه «{deviceName}» قطع یا بازنشانی شد (0x88890004). لطفاً اتصال دستگاه را بررسی کنید.";
        }

        if (hr == AudclntEUnsupportedFormat || msg.Contains("88890008", StringComparison.OrdinalIgnoreCase))
        {
            return $"فرمت صوتی دستگاه «{deviceName}» پشتیبانی نشد (0x88890008). در تنظیمات ویندوز فرمت پیش‌فرض دستگاه را روی 16/24-bit 48000 Hz قرار دهید.";
        }

        return $"خطا در راه‌اندازی «{deviceName}»: {msg}";
    }

    public void Start()
    {
        if (_disposed) return;
        _wavePlayer.Play();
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

        _resampler.ReadResampled(stereoSpan);
        _syncGenerator.MixInto(_isChannelA, OutputSampleRate, stereoSpan);
        _delayLine.Process(stereoSpan);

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
            _wavePlayer?.Stop();
        }
        catch
        {
        }
        try
        {
            _wavePlayer?.Dispose();
        }
        catch
        {
        }
        try
        {
            _activeWasapiDevice?.Dispose();
        }
        catch
        {
        }
    }
}
