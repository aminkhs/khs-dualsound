namespace KhsDualSound.App.Audio;

/// <summary>
/// 4-point Hermite cubic resampler with bounded adaptive micro-drift compensation (±0.5%)
/// to keep multi-device playback in steady buffer equilibrium over hours.
/// </summary>
public sealed class DynamicDriftResampler
{
    private readonly FloatRingBuffer _ring;
    private readonly int _sourceSampleRate;
    private readonly int _targetSampleRate;
    private readonly double _baseRatio;
    private readonly double _targetFillFrames;

    // 4-frame history for cubic Hermite interpolation (stereo interleaved)
    private float _h0L, _h0R;
    private float _h1L, _h1R;
    private float _h2L, _h2R;
    private float _h3L, _h3R;

    private double _phase; // fractional offset between h1 and h2 in [0, 1)
    private double _smoothedFill;
    private bool _primed;
    private float[] _pullScratch = new float[1024];

    public double CurrentDriftPpm { get; private set; }

    public DynamicDriftResampler(
        FloatRingBuffer ring,
        int sourceSampleRate,
        int targetSampleRate,
        int targetBufferMs = 30)
    {
        _ring = ring ?? throw new ArgumentNullException(nameof(ring));
        if (sourceSampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sourceSampleRate));
        if (targetSampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(targetSampleRate));

        _sourceSampleRate = sourceSampleRate;
        _targetSampleRate = targetSampleRate;
        _baseRatio = sourceSampleRate / (double)targetSampleRate;
        _targetFillFrames = Math.Max(128.0, sourceSampleRate * (Math.Clamp(targetBufferMs, 10, 200) / 1000.0));
        _smoothedFill = _targetFillFrames;
    }

    public void Reset()
    {
        _h0L = _h0R = _h1L = _h1R = _h2L = _h2R = _h3L = _h3R = 0f;
        _phase = 0.0;
        _smoothedFill = _targetFillFrames;
        _primed = false;
        CurrentDriftPpm = 0.0;
    }

    public void ReadResampled(Span<float> destStereoInterleaved)
    {
        int outFrames = destStereoInterleaved.Length / 2;
        if (outFrames <= 0)
            return;

        if (!_primed)
        {
            if (_ring.BufferedFrames < Math.Max(4, (int)(_targetFillFrames * 0.4)))
            {
                destStereoInterleaved.Clear();
                return;
            }
            PrimeHistory();
        }

        // Update smoothed fill level and compute bounded drift factor (±0.5% = ±5000 ppm)
        double currentFill = _ring.BufferedFrames;
        _smoothedFill = (_smoothedFill * 0.96) + (currentFill * 0.04);

        double normalizedError = (_smoothedFill - _targetFillFrames) / _targetFillFrames;
        // Deadzone around target to avoid micro-oscillation during steady operation
        double driftAdjust = Math.Abs(normalizedError) < 0.04
            ? 0.0
            : Math.Clamp(normalizedError * 0.0025, -0.005, 0.005);

        CurrentDriftPpm = driftAdjust * 1_000_000.0;
        double step = _baseRatio * (1.0 + driftAdjust);

        // Compute exact number of source frames needed so we do ONE bulk ring-buffer lock per block
        double simPhase = _phase;
        int pullsNeeded = 0;
        for (int i = 0; i < outFrames; i++)
        {
            while (simPhase >= 1.0)
            {
                simPhase -= 1.0;
                pullsNeeded++;
            }
            simPhase += step;
        }

        if (pullsNeeded > 0)
        {
            int neededFloats = pullsNeeded * 2;
            if (_pullScratch.Length < neededFloats)
            {
                _pullScratch = new float[neededFloats];
            }
            _ring.Read(_pullScratch.AsSpan(0, neededFloats));
        }

        int pullCursor = 0;
        for (int i = 0; i < outFrames; i++)
        {
            while (_phase >= 1.0)
            {
                _phase -= 1.0;
                ShiftHistory(_pullScratch[pullCursor], _pullScratch[pullCursor + 1]);
                pullCursor += 2;
            }

            float t = (float)_phase;
            float l = Hermite(_h0L, _h1L, _h2L, _h3L, t);
            float r = Hermite(_h0R, _h1R, _h2R, _h3R, t);

            int idx = i * 2;
            destStereoInterleaved[idx] = l;
            destStereoInterleaved[idx + 1] = r;

            _phase += step;
        }
    }

    private void PrimeHistory()
    {
        Span<float> seed = stackalloc float[8]; // 4 stereo frames
        _ring.Read(seed);
        _h0L = seed[0]; _h0R = seed[1];
        _h1L = seed[2]; _h1R = seed[3];
        _h2L = seed[4]; _h2R = seed[5];
        _h3L = seed[6]; _h3R = seed[7];
        _phase = 0.0;
        _primed = true;
    }

    private void ShiftHistory(float nextL, float nextR)
    {
        _h0L = _h1L; _h0R = _h1R;
        _h1L = _h2L; _h1R = _h2R;
        _h2L = _h3L; _h2R = _h3R;
        _h3L = nextL; _h3R = nextR;
    }

    private static float Hermite(float x0, float x1, float x2, float x3, float t)
    {
        float c0 = x1;
        float c1 = 0.5f * (x2 - x0);
        float c2 = x0 - 2.5f * x1 + 2.0f * x2 - 0.5f * x3;
        float c3 = 0.5f * (x3 - x0) + 1.5f * (x1 - x2);
        return ((c3 * t + c2) * t + c1) * t + c0;
    }
}
