namespace KhsDualSound.App.Audio;

/// <summary>
/// Click-free stereo delay line (0..500 ms) with smooth crossfade when delay changes.
/// </summary>
public sealed class DelayLine
{
    public const int MaxDelayMs = 500;

    private readonly float[] _buffer;
    private readonly int _capacityFrames;
    private readonly int _sampleRate;
    private readonly int _crossfadeTotalSamples;

    private int _writeFrame;
    private int _currentDelayFrames;
    private int _previousDelayFrames;
    private int _crossfadeRemaining;
    private volatile int _targetDelayMs;

    public int DelayMs => _targetDelayMs;

    public DelayLine(int sampleRate, int initialDelayMs = 0)
    {
        if (sampleRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(sampleRate));

        _sampleRate = sampleRate;
        _capacityFrames = (int)Math.Ceiling(sampleRate * (MaxDelayMs + 40) / 1000.0) + 16;
        _buffer = new float[_capacityFrames * 2];
        _crossfadeTotalSamples = Math.Clamp(sampleRate / 50, 64, 960); // ~20ms

        int clamped = Math.Clamp(initialDelayMs, 0, MaxDelayMs);
        _targetDelayMs = clamped;
        _currentDelayFrames = MsToFrames(clamped);
        _previousDelayFrames = _currentDelayFrames;
    }

    public void SetDelayMs(int delayMs)
    {
        _targetDelayMs = Math.Clamp(delayMs, 0, MaxDelayMs);
    }

    public void Reset()
    {
        Array.Clear(_buffer);
        _writeFrame = 0;
        _currentDelayFrames = MsToFrames(_targetDelayMs);
        _previousDelayFrames = _currentDelayFrames;
        _crossfadeRemaining = 0;
    }

    public void Process(Span<float> stereoInterleaved)
    {
        int frames = stereoInterleaved.Length / 2;
        if (frames <= 0)
            return;

        int desiredFrames = MsToFrames(_targetDelayMs);
        if (desiredFrames != _currentDelayFrames && _crossfadeRemaining == 0)
        {
            _previousDelayFrames = _currentDelayFrames;
            _currentDelayFrames = desiredFrames;
            _crossfadeRemaining = _crossfadeTotalSamples;
        }
        else if (desiredFrames != _currentDelayFrames && _crossfadeRemaining > 0)
        {
            // Finish current fade first, or update target seamlessly on next block
        }

        for (int i = 0; i < frames; i++)
        {
            int idx = i * 2;
            float inL = stereoInterleaved[idx];
            float inR = stereoInterleaved[idx + 1];

            int wPos = _writeFrame * 2;
            _buffer[wPos] = inL;
            _buffer[wPos + 1] = inR;

            int curReadFrame = (_writeFrame - _currentDelayFrames + _capacityFrames) % _capacityFrames;
            int curPos = curReadFrame * 2;
            float outL = _buffer[curPos];
            float outR = _buffer[curPos + 1];

            if (_crossfadeRemaining > 0)
            {
                int prevReadFrame = (_writeFrame - _previousDelayFrames + _capacityFrames) % _capacityFrames;
                int prevPos = prevReadFrame * 2;
                float prevL = _buffer[prevPos];
                float prevR = _buffer[prevPos + 1];

                float t = 1f - (_crossfadeRemaining / (float)_crossfadeTotalSamples);
                outL = prevL + (outL - prevL) * t;
                outR = prevR + (outR - prevR) * t;

                _crossfadeRemaining--;
                if (_crossfadeRemaining == 0 && desiredFrames != _currentDelayFrames)
                {
                    _previousDelayFrames = _currentDelayFrames;
                    _currentDelayFrames = desiredFrames;
                    _crossfadeRemaining = _crossfadeTotalSamples;
                }
            }

            stereoInterleaved[idx] = outL;
            stereoInterleaved[idx + 1] = outR;

            _writeFrame = (_writeFrame + 1) % _capacityFrames;
        }
    }

    private int MsToFrames(int ms) => (int)Math.Round(_sampleRate * (ms / 1000.0));
}
