namespace KhsDualSound.App.Audio;

/// <summary>
/// Thread-safe circular buffer for interleaved stereo float frames.
/// </summary>
public sealed class FloatRingBuffer
{
    private readonly float[] _buffer;
    private readonly int _capacityFrames;
    private readonly object _sync = new();

    private int _readFrame;
    private int _writeFrame;
    private int _bufferedFrames;
    private float _lastLeft;
    private float _lastRight;

    public int CapacityFrames => _capacityFrames;

    public int BufferedFrames
    {
        get
        {
            lock (_sync)
            {
                return _bufferedFrames;
            }
        }
    }

    public long OverflowCount { get; private set; }
    public long UnderrunCount { get; private set; }

    public FloatRingBuffer(int capacityFrames)
    {
        if (capacityFrames <= 0)
            throw new ArgumentOutOfRangeException(nameof(capacityFrames));

        _capacityFrames = capacityFrames;
        _buffer = new float[capacityFrames * 2];
    }

    public void Clear()
    {
        lock (_sync)
        {
            _readFrame = 0;
            _writeFrame = 0;
            _bufferedFrames = 0;
            _lastLeft = 0f;
            _lastRight = 0f;
            Array.Clear(_buffer);
        }
    }

    /// <summary>
    /// Writes stereo interleaved frames. If buffer overflows, oldest frames are dropped to keep latency bounded.
    /// </summary>
    public void Write(ReadOnlySpan<float> stereoInterleaved)
    {
        int incomingFrames = stereoInterleaved.Length / 2;
        if (incomingFrames <= 0)
            return;

        lock (_sync)
        {
            int sourceStartFrame = 0;
            if (incomingFrames >= _capacityFrames)
            {
                sourceStartFrame = incomingFrames - _capacityFrames;
                incomingFrames = _capacityFrames;
                _readFrame = 0;
                _writeFrame = 0;
                _bufferedFrames = 0;
                OverflowCount++;
            }
            else if (_bufferedFrames + incomingFrames > _capacityFrames)
            {
                int drop = (_bufferedFrames + incomingFrames) - _capacityFrames;
                _readFrame = (_readFrame + drop) % _capacityFrames;
                _bufferedFrames -= drop;
                OverflowCount++;
            }

            int srcOffset = sourceStartFrame * 2;
            int firstFrames = Math.Min(incomingFrames, _capacityFrames - _writeFrame);
            int firstSamples = firstFrames * 2;
            stereoInterleaved.Slice(srcOffset, firstSamples).CopyTo(_buffer.AsSpan(_writeFrame * 2, firstSamples));

            int remainingFrames = incomingFrames - firstFrames;
            if (remainingFrames > 0)
            {
                int remainingSamples = remainingFrames * 2;
                stereoInterleaved.Slice(srcOffset + firstSamples, remainingSamples).CopyTo(_buffer.AsSpan(0, remainingSamples));
            }

            _writeFrame = (_writeFrame + incomingFrames) % _capacityFrames;
            _bufferedFrames += incomingFrames;
        }
    }

    /// <summary>
    /// Reads up to requested stereo frames, smoothly decaying to zero on underrun to avoid clicks.
    /// Returns the number of real frames read from the ring buffer.
    /// </summary>
    public int Read(Span<float> destStereoInterleaved)
    {
        int requestedFrames = destStereoInterleaved.Length / 2;
        if (requestedFrames <= 0)
            return 0;

        int framesRead;
        lock (_sync)
        {
            framesRead = Math.Min(requestedFrames, _bufferedFrames);
            if (framesRead > 0)
            {
                int firstFrames = Math.Min(framesRead, _capacityFrames - _readFrame);
                int firstSamples = firstFrames * 2;
                _buffer.AsSpan(_readFrame * 2, firstSamples).CopyTo(destStereoInterleaved[..firstSamples]);

                int remainingFrames = framesRead - firstFrames;
                if (remainingFrames > 0)
                {
                    int remainingSamples = remainingFrames * 2;
                    _buffer.AsSpan(0, remainingSamples).CopyTo(destStereoInterleaved.Slice(firstSamples, remainingSamples));
                }

                _readFrame = (_readFrame + framesRead) % _capacityFrames;
                _bufferedFrames -= framesRead;

                int lastIdx = (framesRead - 1) * 2;
                _lastLeft = destStereoInterleaved[lastIdx];
                _lastRight = destStereoInterleaved[lastIdx + 1];
            }

            if (framesRead < requestedFrames)
            {
                UnderrunCount++;
            }
        }

        if (framesRead < requestedFrames)
        {
            float l = _lastLeft;
            float r = _lastRight;
            for (int f = framesRead; f < requestedFrames; f++)
            {
                l *= 0.90f;
                r *= 0.90f;
                if (MathF.Abs(l) < 1e-6f) l = 0f;
                if (MathF.Abs(r) < 1e-6f) r = 0f;
                destStereoInterleaved[f * 2] = l;
                destStereoInterleaved[f * 2 + 1] = r;
            }
            _lastLeft = l;
            _lastRight = r;
        }

        return framesRead;
    }
}
