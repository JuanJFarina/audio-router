using AudioRouter.Core.Capture;
using AudioRouter.Core.Models;
using AudioRouter.Core.Processing;
using AudioRouter.Core.Routing;
using AudioRouter.Core.Surround;

namespace AudioRouter.Core.Engine;

public sealed class AudioPipeline
{
    private readonly object _gate = new();
    private readonly CircularBuffer _sourceBuffer;
    private readonly float[] _sourceFrame;
    private readonly float[] _mixedFrame;
    private readonly float[] _processedFrame;
    private readonly ParametricEQ _equalizer;
    private readonly StereoUpmixer _stereoUpmixer;
    private readonly SurroundDecoder _surroundDecoder;
    private float[] _sourceScratch = [];
    private MixMatrix _mixMatrix;
    private SurroundConfiguration _surroundConfiguration;
    private SpeakerRole _role;
    private double _readPositionFrames;
    private double _manualDelayFrames;
    private double _resampleRatio = 1.0;
    private double _driftTrimRatio = 1.0;
    private float _gainLinear = 1f;

    public AudioPipeline(
        CircularBuffer sourceBuffer,
        int sourceChannels,
        OutputDeviceConfiguration outputConfiguration,
        SurroundConfiguration surroundConfiguration)
    {
        _sourceBuffer = sourceBuffer;
        SourceChannels = sourceChannels;
        OutputChannels = Math.Max(1, outputConfiguration.OutputChannelCount);
        _sourceFrame = new float[sourceChannels];
        _mixedFrame = new float[OutputChannels];
        _processedFrame = new float[OutputChannels];
        _equalizer = new ParametricEQ(OutputChannels, outputConfiguration.EqualizerBands);
        _stereoUpmixer = new StereoUpmixer(OutputChannels, surroundConfiguration);
        _surroundDecoder = new SurroundDecoder(Math.Max(6, sourceChannels), OutputChannels, outputConfiguration.Role, surroundConfiguration);
        _mixMatrix = CreateMatrix(outputConfiguration, surroundConfiguration);
        _surroundConfiguration = surroundConfiguration;
        Update(outputConfiguration, surroundConfiguration);
        ResetToLivePosition();
    }

    public int SourceChannels { get; }

    public int OutputChannels { get; }

    public double CurrentResampleRatio
    {
        get
        {
            lock (_gate)
            {
                return _resampleRatio * _driftTrimRatio;
            }
        }
    }

    public void Update(OutputDeviceConfiguration outputConfiguration, SurroundConfiguration surroundConfiguration)
    {
        lock (_gate)
        {
            _role = outputConfiguration.Role;
            _surroundConfiguration = surroundConfiguration;
            _manualDelayFrames = AudioFormat.MillisecondsToFrames(outputConfiguration.DelayMilliseconds);
            _gainLinear = AudioFormat.DbToLinear(outputConfiguration.GainDb);
            _driftTrimRatio = 1.0 + (outputConfiguration.DriftTrimPpm / 1_000_000.0);
            _mixMatrix = CreateMatrix(outputConfiguration, surroundConfiguration);
            _equalizer.UpdateBands(outputConfiguration.EqualizerBands);
            _equalizer.Reset();
            _stereoUpmixer.UpdateConfiguration(surroundConfiguration);
            _stereoUpmixer.Reset();
            _surroundDecoder.UpdateConfiguration(Math.Max(6, SourceChannels), OutputChannels, _role, surroundConfiguration);
        }
    }

    public void SetResampleRatio(double ratio)
    {
        lock (_gate)
        {
            _resampleRatio = Math.Clamp(ratio, 0.999, 1.001);
        }
    }

    public void ResetToLivePosition()
    {
        lock (_gate)
        {
            var liveFrame = _sourceBuffer.WritePositionFrames - AudioFormat.MillisecondsToFrames(AudioFormat.TargetBufferedMilliseconds);
            _readPositionFrames = Math.Max(_sourceBuffer.OldestAvailableFrame, liveFrame);
            _equalizer.Reset();
            _stereoUpmixer.Reset();
        }
    }

    public void ReadNextFrames(Span<float> destination)
    {
        if (destination.Length % OutputChannels != 0)
        {
            throw new ArgumentException("Destination length must be divisible by the output channel count.", nameof(destination));
        }

        lock (_gate)
        {
            var frameCount = destination.Length / OutputChannels;
            var effectiveRatio = _resampleRatio * _driftTrimRatio;
            EnsureSourceScratchCapacity(frameCount);

            var startingFramePosition = _readPositionFrames - _manualDelayFrames;
            _sourceBuffer.ReadInterpolatedFrames(
                startingFramePosition,
                effectiveRatio,
                _sourceScratch.AsSpan(0, frameCount * SourceChannels));

            for (var frame = 0; frame < frameCount; frame++)
            {
                var sourceOffset = frame * SourceChannels;
                Array.Copy(_sourceScratch, sourceOffset, _sourceFrame, 0, SourceChannels);

                if (_surroundConfiguration.Mode == SurroundMode.Advanced51 && SourceChannels >= 6)
                {
                    _surroundDecoder.DecodeFrame(_sourceFrame, _mixedFrame);
                }
                else
                {
                    _mixMatrix.MixFrame(_sourceFrame, _mixedFrame);
                }

                if (_surroundConfiguration.Mode == SurroundMode.StereoUpmix)
                {
                    _stereoUpmixer.Process(_role, _mixedFrame, _processedFrame);
                }
                else
                {
                    _mixedFrame.AsSpan().CopyTo(_processedFrame);
                }

                _equalizer.ProcessFrame(_processedFrame);

                var destinationOffset = frame * OutputChannels;
                for (var channel = 0; channel < OutputChannels; channel++)
                {
                    destination[destinationOffset + channel] = _processedFrame[channel] * _gainLinear;
                }

                _readPositionFrames += effectiveRatio;
            }
        }
    }

    private void EnsureSourceScratchCapacity(int frameCount)
    {
        var requiredSamples = frameCount * SourceChannels;
        if (_sourceScratch.Length < requiredSamples)
        {
            _sourceScratch = new float[requiredSamples];
        }
    }

    private MixMatrix CreateMatrix(OutputDeviceConfiguration outputConfiguration, SurroundConfiguration surroundConfiguration)
    {
        var expectedLength = SourceChannels * OutputChannels;
        if (outputConfiguration.MatrixGains.Length == expectedLength)
        {
            return MixMatrix.FromArray(SourceChannels, OutputChannels, outputConfiguration.MatrixGains);
        }

        return ChannelMapper.CreatePreset(SourceChannels, OutputChannels, outputConfiguration.Role, surroundConfiguration);
    }
}
