using AudioRouter.Core.Routing;
using Xunit;

namespace AudioRouter.Tests;

public sealed class MixMatrixTests
{
    [Fact]
    public void MixFrame_AppliesStereoPassthrough()
    {
        var matrix = new MixMatrix(2, 2);
        matrix.SetGain(0, 0, 1f);
        matrix.SetGain(1, 1, 1f);

        Span<float> output = stackalloc float[2];
        matrix.MixFrame([0.25f, -0.5f], output);

        Assert.Equal(0.25f, output[0], 3);
        Assert.Equal(-0.5f, output[1], 3);
    }

    [Fact]
    public void MixFrame_CanBlendChannelsIntoBothOutputs()
    {
        var matrix = new MixMatrix(2, 2);
        matrix.SetGain(0, 0, 1f);
        matrix.SetGain(1, 0, 0.5f);
        matrix.SetGain(0, 1, -0.5f);
        matrix.SetGain(1, 1, 1f);

        Span<float> output = stackalloc float[2];
        matrix.MixFrame([1f, 0.5f], output);

        Assert.Equal(1.25f, output[0], 3);
        Assert.Equal(0f, output[1], 3);
    }
}
