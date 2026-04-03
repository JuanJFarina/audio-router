using AudioRouter.Core.Capture;
using Xunit;

namespace AudioRouter.Tests;

public sealed class CircularBufferTests
{
    [Fact]
    public void ReadInterpolatedFrame_ReturnsInterpolatedValues()
    {
        var buffer = new CircularBuffer(capacityFrames: 8, channelCount: 2);
        buffer.Write([1f, 2f, 3f, 4f]);

        Span<float> output = stackalloc float[2];
        buffer.ReadInterpolatedFrame(0.5, output);

        Assert.Equal(2f, output[0], 3);
        Assert.Equal(3f, output[1], 3);
    }

    [Fact]
    public void ReadInterpolatedFrame_ReturnsZerosOutsideAvailableRange()
    {
        var buffer = new CircularBuffer(capacityFrames: 2, channelCount: 2);
        buffer.Write([1f, 2f, 3f, 4f, 5f, 6f]);

        Span<float> output = stackalloc float[2];
        buffer.ReadInterpolatedFrame(0, output);

        Assert.Equal(0f, output[0], 3);
        Assert.Equal(0f, output[1], 3);
    }

    [Fact]
    public void ReadInterpolatedFrames_ReturnsMultipleInterpolatedFrames()
    {
        var buffer = new CircularBuffer(capacityFrames: 8, channelCount: 2);
        buffer.Write([1f, 2f, 3f, 4f, 5f, 6f]);

        var output = new float[4];
        buffer.ReadInterpolatedFrames(0.5, 1.0, output);

        Assert.Equal(2f, output[0], 3);
        Assert.Equal(3f, output[1], 3);
        Assert.Equal(4f, output[2], 3);
        Assert.Equal(5f, output[3], 3);
    }
}
