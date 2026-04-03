using NAudio.Wave;

namespace AudioRouter.Core.Engine;

public static class AudioFormat
{
    public const int SampleRate = 48_000;
    public const int DefaultInputChannels = 2;
    public const int DefaultOutputChannels = 2;
    public const int CaptureBufferMilliseconds = 80;
    public const int RenderLatencyMilliseconds = 120;
    public const int OutputPumpMilliseconds = 20;
    public const int TargetBufferedMilliseconds = 250;
    public const int StartupWarmupMilliseconds = 200;
    public const int SourceStartupTimeoutMilliseconds = 3_000;
    public const int SyncIntervalMilliseconds = 250;

    public static WaveFormat CreateEngineWaveFormat(int channels) =>
        WaveFormat.CreateIeeeFloatWaveFormat(SampleRate, channels);

    public static int MillisecondsToFrames(double milliseconds) =>
        Math.Max(0, (int)Math.Round(SampleRate * milliseconds / 1000.0));

    public static string[] GetChannelLabels(int channelCount) =>
        channelCount switch
        {
            1 => ["Mono"],
            2 => ["Left", "Right"],
            4 => ["Front Left", "Front Right", "Rear Left", "Rear Right"],
            6 => ["Front Left", "Front Right", "Center", "LFE", "Rear Left", "Rear Right"],
            8 => ["Front Left", "Front Right", "Center", "LFE", "Rear Left", "Rear Right", "Side Left", "Side Right"],
            _ => Enumerable.Range(1, channelCount).Select(index => $"Channel {index}").ToArray(),
        };

    public static float DbToLinear(double gainDb) =>
        (float)Math.Pow(10.0, gainDb / 20.0);

    public static double LinearToDb(double linear) =>
        linear <= 0
            ? double.NegativeInfinity
            : 20.0 * Math.Log10(linear);
}
