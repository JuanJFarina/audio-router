namespace AudioRouter.Core.Capture;

public sealed class CircularBuffer
{
    private readonly object _gate = new();
    private readonly float[] _buffer;
    private long _writePositionFrames;

    public CircularBuffer(int capacityFrames, int channelCount)
    {
        if (capacityFrames <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capacityFrames));
        }

        if (channelCount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(channelCount));
        }

        CapacityFrames = capacityFrames;
        ChannelCount = channelCount;
        _buffer = new float[capacityFrames * channelCount];
    }

    public int CapacityFrames { get; }

    public int ChannelCount { get; }

    public long WritePositionFrames
    {
        get
        {
            lock (_gate)
            {
                return _writePositionFrames;
            }
        }
    }

    public long OldestAvailableFrame
    {
        get
        {
            lock (_gate)
            {
                return Math.Max(0, _writePositionFrames - CapacityFrames);
            }
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            Array.Clear(_buffer);
            _writePositionFrames = 0;
        }
    }

    public long Write(ReadOnlySpan<float> samples)
    {
        if (samples.Length % ChannelCount != 0)
        {
            throw new ArgumentException("Samples length must be divisible by the channel count.", nameof(samples));
        }

        lock (_gate)
        {
            var frameCount = samples.Length / ChannelCount;

            for (var frame = 0; frame < frameCount; frame++)
            {
                var frameIndex = (int)((_writePositionFrames + frame) % CapacityFrames);
                var destinationOffset = frameIndex * ChannelCount;
                var sourceOffset = frame * ChannelCount;

                for (var channel = 0; channel < ChannelCount; channel++)
                {
                    _buffer[destinationOffset + channel] = samples[sourceOffset + channel];
                }
            }

            _writePositionFrames += frameCount;
            return _writePositionFrames;
        }
    }

    public void ReadInterpolatedFrame(double framePosition, Span<float> destination)
    {
        if (destination.Length < ChannelCount)
        {
            throw new ArgumentException("Destination span is smaller than the channel count.", nameof(destination));
        }

        lock (_gate)
        {
            if (_writePositionFrames <= 0)
            {
                destination[..ChannelCount].Clear();
                return;
            }

            var oldest = Math.Max(0, _writePositionFrames - CapacityFrames);
            var newest = _writePositionFrames - 1;

            if (framePosition < oldest || framePosition > newest)
            {
                destination[..ChannelCount].Clear();
                return;
            }

            var floorFrame = (long)Math.Floor(framePosition);
            var nextFrame = Math.Min(floorFrame + 1, newest);
            var fraction = (float)(framePosition - floorFrame);

            for (var channel = 0; channel < ChannelCount; channel++)
            {
                var current = ReadSampleUnsafe(floorFrame, channel);
                var next = ReadSampleUnsafe(nextFrame, channel);
                destination[channel] = current + ((next - current) * fraction);
            }
        }
    }

    public void ReadInterpolatedFrames(double startingFramePosition, double stepFrames, Span<float> destination)
    {
        if (destination.Length % ChannelCount != 0)
        {
            throw new ArgumentException("Destination length must be divisible by the channel count.", nameof(destination));
        }

        lock (_gate)
        {
            if (_writePositionFrames <= 0)
            {
                destination.Clear();
                return;
            }

            var oldest = Math.Max(0, _writePositionFrames - CapacityFrames);
            var newest = _writePositionFrames - 1;
            var frameCount = destination.Length / ChannelCount;

            for (var frame = 0; frame < frameCount; frame++)
            {
                var framePosition = startingFramePosition + (frame * stepFrames);
                var destinationOffset = frame * ChannelCount;

                if (framePosition < oldest || framePosition > newest)
                {
                    destination.Slice(destinationOffset, ChannelCount).Clear();
                    continue;
                }

                var floorFrame = (long)Math.Floor(framePosition);
                var nextFrame = Math.Min(floorFrame + 1, newest);
                var fraction = (float)(framePosition - floorFrame);

                for (var channel = 0; channel < ChannelCount; channel++)
                {
                    var current = ReadSampleUnsafe(floorFrame, channel);
                    var next = ReadSampleUnsafe(nextFrame, channel);
                    destination[destinationOffset + channel] = current + ((next - current) * fraction);
                }
            }
        }
    }

    private float ReadSampleUnsafe(long frameIndex, int channel) =>
        _buffer[((int)(frameIndex % CapacityFrames) * ChannelCount) + channel];
}
