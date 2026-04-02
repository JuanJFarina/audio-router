using AudioRouter.Core.Engine;
using AudioRouter.Core.Models;

namespace AudioRouter.Core.Routing;

public static class ChannelMapper
{
    public static MixMatrix CreateDefault(int sourceChannels, int outputChannels = AudioFormat.DefaultOutputChannels)
    {
        var matrix = new MixMatrix(sourceChannels, outputChannels);

        if (sourceChannels == 1)
        {
            for (var output = 0; output < outputChannels; output++)
            {
                matrix.SetGain(0, output, 1f);
            }

            return matrix;
        }

        if (outputChannels >= 1)
        {
            matrix.SetGain(0, 0, 1f);
        }

        if (sourceChannels >= 2 && outputChannels >= 2)
        {
            matrix.SetGain(1, 1, 1f);
        }

        return matrix;
    }

    public static MixMatrix CreatePreset(
        int sourceChannels,
        int outputChannels,
        SpeakerRole role,
        SurroundConfiguration surround)
    {
        if (surround.Mode == SurroundMode.Advanced51 && sourceChannels >= 6)
        {
            return CreateAdvanced51Preset(sourceChannels, outputChannels, role, surround);
        }

        if (surround.Mode == SurroundMode.StereoUpmix && sourceChannels >= 2)
        {
            return CreateStereoUpmixPreset(sourceChannels, outputChannels, role, surround);
        }

        return role switch
        {
            SpeakerRole.CenterFill => CreateCenterFillPreset(sourceChannels, outputChannels, surround),
            _ => CreateDefault(sourceChannels, outputChannels),
        };
    }

    private static MixMatrix CreateStereoUpmixPreset(
        int sourceChannels,
        int outputChannels,
        SpeakerRole role,
        SurroundConfiguration surround)
    {
        return role switch
        {
            SpeakerRole.CenterFill => CreateCenterFillPreset(sourceChannels, outputChannels, surround),
            SpeakerRole.Rear => CreateRearAmbiencePreset(sourceChannels, outputChannels, surround),
            _ => CreateDefault(sourceChannels, outputChannels),
        };
    }

    private static MixMatrix CreateCenterFillPreset(
        int sourceChannels,
        int outputChannels,
        SurroundConfiguration surround)
    {
        var matrix = new MixMatrix(sourceChannels, outputChannels);
        var gain = AudioFormat.DbToLinear(surround.CenterMixGainDb) * 0.5f;

        if (sourceChannels >= 1 && outputChannels >= 1)
        {
            matrix.SetGain(0, 0, gain);
        }

        if (sourceChannels >= 2 && outputChannels >= 1)
        {
            matrix.SetGain(1, 0, gain);
        }

        if (outputChannels >= 2)
        {
            if (sourceChannels >= 1)
            {
                matrix.SetGain(0, 1, gain);
            }

            if (sourceChannels >= 2)
            {
                matrix.SetGain(1, 1, gain);
            }
        }

        return matrix;
    }

    private static MixMatrix CreateRearAmbiencePreset(
        int sourceChannels,
        int outputChannels,
        SurroundConfiguration surround)
    {
        var matrix = new MixMatrix(sourceChannels, outputChannels);
        var gain = AudioFormat.DbToLinear(surround.RearAmbienceGainDb) * 0.5f;

        if (sourceChannels >= 2 && outputChannels >= 2)
        {
            matrix.SetGain(0, 0, gain);
            matrix.SetGain(1, 0, -gain);
            matrix.SetGain(0, 1, -gain);
            matrix.SetGain(1, 1, gain);
            return matrix;
        }

        if (sourceChannels >= 1)
        {
            for (var output = 0; output < outputChannels; output++)
            {
                matrix.SetGain(0, output, gain);
            }
        }

        return matrix;
    }

    private static MixMatrix CreateAdvanced51Preset(
        int sourceChannels,
        int outputChannels,
        SpeakerRole role,
        SurroundConfiguration surround)
    {
        var matrix = new MixMatrix(sourceChannels, outputChannels);
        var centerGain = AudioFormat.DbToLinear(surround.CenterMixGainDb) * 0.5f;
        var lfeGain = AudioFormat.DbToLinear(surround.LfeGainDb) * 0.5f;

        switch (role)
        {
            case SpeakerRole.Rear:
                if (outputChannels >= 1)
                {
                    matrix.SetGain(4, 0, 1f);
                    matrix.SetGain(3, 0, lfeGain);
                }

                if (outputChannels >= 2)
                {
                    matrix.SetGain(5, 1, 1f);
                    matrix.SetGain(3, 1, lfeGain);
                }

                break;

            case SpeakerRole.CenterFill:
                if (outputChannels >= 1)
                {
                    matrix.SetGain(2, 0, centerGain);
                    matrix.SetGain(3, 0, lfeGain);
                }

                if (outputChannels >= 2)
                {
                    matrix.SetGain(2, 1, centerGain);
                    matrix.SetGain(3, 1, lfeGain);
                }

                break;

            default:
                if (outputChannels >= 1)
                {
                    matrix.SetGain(0, 0, 1f);
                    matrix.SetGain(3, 0, lfeGain);
                }

                if (outputChannels >= 2)
                {
                    matrix.SetGain(1, 1, 1f);
                    matrix.SetGain(3, 1, lfeGain);
                }

                break;
        }

        return matrix;
    }
}
