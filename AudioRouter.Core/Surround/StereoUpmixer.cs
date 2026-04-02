using AudioRouter.Core.Engine;
using AudioRouter.Core.Models;

namespace AudioRouter.Core.Surround;

public sealed class StereoUpmixer
{
    private readonly int _channelCount;
    private readonly float[] _rearState;
    private float[] _delayBuffer = [];
    private int _delayFrames;
    private int _writeFrameIndex;

    public StereoUpmixer(int channelCount, SurroundConfiguration configuration)
    {
        if (channelCount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(channelCount));
        }

        _channelCount = channelCount;
        _rearState = new float[channelCount];
        UpdateConfiguration(configuration);
    }

    public void UpdateConfiguration(SurroundConfiguration configuration)
    {
        _delayFrames = AudioFormat.MillisecondsToFrames(configuration.RearDelayMilliseconds);
        var requiredFrames = Math.Max(1, _delayFrames + 1);

        if (_delayBuffer.Length != requiredFrames * _channelCount)
        {
            _delayBuffer = new float[requiredFrames * _channelCount];
            Array.Clear(_rearState);
            _writeFrameIndex = 0;
        }
    }

    public void Reset()
    {
        Array.Clear(_delayBuffer);
        Array.Clear(_rearState);
        _writeFrameIndex = 0;
    }

    public void Process(SpeakerRole role, ReadOnlySpan<float> inputFrame, Span<float> outputFrame)
    {
        if (outputFrame.Length < _channelCount)
        {
            throw new ArgumentException("Output frame is smaller than the configured channel count.", nameof(outputFrame));
        }

        if (role != SpeakerRole.Rear)
        {
            inputFrame[.._channelCount].CopyTo(outputFrame);
            return;
        }

        var frameCapacity = _delayBuffer.Length / _channelCount;
        var readFrameIndex = (_writeFrameIndex + frameCapacity - _delayFrames) % frameCapacity;

        for (var channel = 0; channel < _channelCount; channel++)
        {
            _delayBuffer[(_writeFrameIndex * _channelCount) + channel] = inputFrame[channel];
        }

        for (var channel = 0; channel < _channelCount; channel++)
        {
            var delayed = _delayBuffer[(readFrameIndex * _channelCount) + channel];
            _rearState[channel] = (_rearState[channel] * 0.75f) + (delayed * 0.25f);
            outputFrame[channel] = _rearState[channel];
        }

        _writeFrameIndex = (_writeFrameIndex + 1) % frameCapacity;
    }
}
