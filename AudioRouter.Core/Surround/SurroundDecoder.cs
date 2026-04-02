using AudioRouter.Core.Models;
using AudioRouter.Core.Routing;

namespace AudioRouter.Core.Surround;

public sealed class SurroundDecoder
{
    private MixMatrix _matrix = new(6, 2);

    public SurroundDecoder(int sourceChannels, int outputChannels, SpeakerRole role, SurroundConfiguration configuration)
    {
        UpdateConfiguration(sourceChannels, outputChannels, role, configuration);
    }

    public void UpdateConfiguration(int sourceChannels, int outputChannels, SpeakerRole role, SurroundConfiguration configuration)
    {
        var advancedConfiguration = new SurroundConfiguration
        {
            Mode = SurroundMode.Advanced51,
            RearDelayMilliseconds = configuration.RearDelayMilliseconds,
            RearAmbienceGainDb = configuration.RearAmbienceGainDb,
            CenterMixGainDb = configuration.CenterMixGainDb,
            LfeGainDb = configuration.LfeGainDb,
        };

        _matrix = ChannelMapper.CreatePreset(sourceChannels, outputChannels, role, advancedConfiguration);
    }

    public void DecodeFrame(ReadOnlySpan<float> inputFrame, Span<float> outputFrame) =>
        _matrix.MixFrame(inputFrame, outputFrame);
}
