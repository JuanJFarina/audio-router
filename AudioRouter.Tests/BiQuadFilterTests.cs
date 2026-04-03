using AudioRouter.Core.Models;
using AudioRouter.Core.Processing;
using Xunit;

namespace AudioRouter.Tests;

public sealed class BiQuadFilterTests
{
    [Fact]
    public void IdentityCoefficients_DoNotChangeSignal()
    {
        var filter = new BiQuadFilter(BiQuadCoefficients.Identity);
        var input = new[] { 0.1f, -0.2f, 0.35f, -0.4f };

        foreach (var sample in input)
        {
            var output = filter.Transform(sample);
            Assert.Equal(sample, output, 5);
        }
    }

    [Fact]
    public void LowPassFilter_ProducesFiniteStableOutput()
    {
        var coefficients = FilterDesign.Create(FilterType.LowPass, 48_000, 2_000, 0.707, 0);
        var filter = new BiQuadFilter(coefficients);

        float output = 0;
        for (var i = 0; i < 2048; i++)
        {
            output = filter.Transform(1f);
            Assert.False(float.IsNaN(output));
            Assert.False(float.IsInfinity(output));
        }

        Assert.InRange(output, 0.8f, 1.2f);
    }
}
