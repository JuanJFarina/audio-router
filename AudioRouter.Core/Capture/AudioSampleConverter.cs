using System.Buffers.Binary;
using NAudio.Wave;

namespace AudioRouter.Core.Capture;

internal static class AudioSampleConverter
{
    public static float[] ToFloatBuffer(byte[] buffer, int bytesRecorded, WaveFormat format)
    {
        if (bytesRecorded <= 0)
        {
            return [];
        }

        var bitsPerSample = format.BitsPerSample;
        var bytesPerSample = Math.Max(1, bitsPerSample / 8);
        var sampleCount = bytesRecorded / bytesPerSample;
        var samples = new float[sampleCount];

        if (IsFloatFormat(format) && bitsPerSample == 32)
        {
            Buffer.BlockCopy(buffer, 0, samples, 0, bytesRecorded);
            return samples;
        }

        if (IsFloatFormat(format) && bitsPerSample == 64)
        {
            for (var i = 0; i < sampleCount; i++)
            {
                samples[i] = (float)BitConverter.ToDouble(buffer, i * bytesPerSample);
            }

            return samples;
        }

        switch (bitsPerSample)
        {
            case 16:
                for (var i = 0; i < sampleCount; i++)
                {
                    samples[i] = BinaryPrimitives.ReadInt16LittleEndian(
                        new ReadOnlySpan<byte>(buffer, i * bytesPerSample, bytesPerSample)) / 32768f;
                }

                return samples;

            case 24:
                for (var i = 0; i < sampleCount; i++)
                {
                    var offset = i * bytesPerSample;
                    var sample =
                        buffer[offset] |
                        (buffer[offset + 1] << 8) |
                        (buffer[offset + 2] << 16);

                    if ((sample & 0x00800000) != 0)
                    {
                        sample |= unchecked((int)0xFF000000);
                    }

                    samples[i] = sample / 8388608f;
                }

                return samples;

            case 32:
                for (var i = 0; i < sampleCount; i++)
                {
                    samples[i] = BinaryPrimitives.ReadInt32LittleEndian(
                        new ReadOnlySpan<byte>(buffer, i * bytesPerSample, bytesPerSample)) / 2147483648f;
                }

                return samples;

            default:
                throw new NotSupportedException($"Unsupported capture format: {format.Encoding} / {bitsPerSample} bits.");
        }
    }

    private static bool IsFloatFormat(WaveFormat format) =>
        format.Encoding == WaveFormatEncoding.IeeeFloat ||
        (format.Encoding == WaveFormatEncoding.Extensible && format.BitsPerSample is 32 or 64);
}
