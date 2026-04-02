namespace AudioRouter.Core.Routing;

public sealed class MixMatrix
{
    private readonly float[] _gains;

    public MixMatrix(int inputChannels, int outputChannels)
    {
        if (inputChannels <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(inputChannels));
        }

        if (outputChannels <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(outputChannels));
        }

        InputChannels = inputChannels;
        OutputChannels = outputChannels;
        _gains = new float[inputChannels * outputChannels];
    }

    public int InputChannels { get; }

    public int OutputChannels { get; }

    public float[] ToArray() => [.. _gains];

    public float GetGain(int inputChannel, int outputChannel) =>
        _gains[GetIndex(inputChannel, outputChannel)];

    public void SetGain(int inputChannel, int outputChannel, float gain) =>
        _gains[GetIndex(inputChannel, outputChannel)] = gain;

    public void Load(ReadOnlySpan<float> gains)
    {
        if (gains.Length != _gains.Length)
        {
            throw new ArgumentException("Matrix gain array length does not match the matrix shape.", nameof(gains));
        }

        gains.CopyTo(_gains);
    }

    public void MixFrame(ReadOnlySpan<float> inputFrame, Span<float> outputFrame)
    {
        if (inputFrame.Length < InputChannels)
        {
            throw new ArgumentException("Input frame is smaller than the input channel count.", nameof(inputFrame));
        }

        if (outputFrame.Length < OutputChannels)
        {
            throw new ArgumentException("Output frame is smaller than the output channel count.", nameof(outputFrame));
        }

        outputFrame[..OutputChannels].Clear();

        for (var output = 0; output < OutputChannels; output++)
        {
            var sum = 0f;
            for (var input = 0; input < InputChannels; input++)
            {
                sum += inputFrame[input] * _gains[GetIndex(input, output)];
            }

            outputFrame[output] = sum;
        }
    }

    public static MixMatrix FromArray(int inputChannels, int outputChannels, ReadOnlySpan<float> gains)
    {
        var matrix = new MixMatrix(inputChannels, outputChannels);
        matrix.Load(gains);
        return matrix;
    }

    private int GetIndex(int inputChannel, int outputChannel)
    {
        if (inputChannel < 0 || inputChannel >= InputChannels)
        {
            throw new ArgumentOutOfRangeException(nameof(inputChannel));
        }

        if (outputChannel < 0 || outputChannel >= OutputChannels)
        {
            throw new ArgumentOutOfRangeException(nameof(outputChannel));
        }

        return (inputChannel * OutputChannels) + outputChannel;
    }
}
