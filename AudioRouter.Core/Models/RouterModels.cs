using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace AudioRouter.Core.Models;

public enum AudioIngressMode
{
    VirtualPlayback,
    Loopback,
}

public enum SpeakerRole
{
    None,
    Front,
    Rear,
    CenterFill,
    Custom,
}

public enum SurroundMode
{
    Stereo,
    StereoUpmix,
    Advanced51,
}

public enum RouterLifecycleState
{
    Stopped,
    Starting,
    Running,
    Stopping,
    Faulted,
}

public enum OutputRuntimeState
{
    Requested,
    WaitingForSource,
    Starting,
    Running,
    Failed,
    Stopping,
    Stopped,
}

public enum ApplyConfigurationOutcome
{
    NotRunning,
    Applied,
    RestartRequired,
}

public enum FilterType
{
    Peak,
    LowShelf,
    HighShelf,
    LowPass,
    HighPass,
}

public sealed class AudioDeviceInfo
{
    public string Id { get; set; } = string.Empty;

    public string FriendlyName { get; set; } = string.Empty;

    public DataFlow Flow { get; set; }

    public string State { get; set; } = string.Empty;

    public bool IsDefault { get; set; }

    public bool IsBluetooth { get; set; }

    public int ChannelCount { get; set; }

    public int SampleRate { get; set; }

    public override string ToString() => FriendlyName;
}

public sealed class AudioSourceDescriptor
{
    public string DeviceId { get; set; } = string.Empty;

    public string FriendlyName { get; set; } = string.Empty;

    public AudioIngressMode Mode { get; set; }

    public int ChannelCount { get; set; } = 2;

    public WaveFormat? WaveFormat { get; set; }
}

public sealed class AudioSourceConfiguration
{
    public AudioIngressMode Mode { get; set; } = AudioIngressMode.VirtualPlayback;

    public string DeviceId { get; set; } = string.Empty;

    public int ChannelCount { get; set; } = 2;
}

public sealed class EqBandConfiguration
{
    public bool IsEnabled { get; set; } = true;

    public FilterType Type { get; set; } = FilterType.Peak;

    public double Frequency { get; set; } = 1000;

    public double GainDb { get; set; }

    public double Q { get; set; } = 0.707;
}

public sealed class SurroundConfiguration
{
    public SurroundMode Mode { get; set; } = SurroundMode.Stereo;

    public double RearDelayMilliseconds { get; set; } = 20;

    public double RearAmbienceGainDb { get; set; } = -6;

    public double CenterMixGainDb { get; set; } = -3;

    public double LfeGainDb { get; set; } = -12;
}

public sealed class OutputDeviceConfiguration
{
    public string DeviceId { get; set; } = string.Empty;

    public string FriendlyName { get; set; } = string.Empty;

    public bool IsEnabled { get; set; } = true;

    public int OutputChannelCount { get; set; } = 2;

    public double DelayMilliseconds { get; set; }

    public SpeakerRole Role { get; set; } = SpeakerRole.Front;

    public double GainDb { get; set; }

    public double DriftTrimPpm { get; set; }

    public float[] MatrixGains { get; set; } = [1f, 0f, 0f, 1f];

    public List<EqBandConfiguration> EqualizerBands { get; set; } = CreateDefaultEqBands();

    public static List<EqBandConfiguration> CreateDefaultEqBands() =>
    [
        new EqBandConfiguration { Frequency = 32, Type = FilterType.LowShelf },
        new EqBandConfiguration { Frequency = 64, Type = FilterType.Peak },
        new EqBandConfiguration { Frequency = 125, Type = FilterType.Peak },
        new EqBandConfiguration { Frequency = 250, Type = FilterType.Peak },
        new EqBandConfiguration { Frequency = 500, Type = FilterType.Peak },
        new EqBandConfiguration { Frequency = 1000, Type = FilterType.Peak },
        new EqBandConfiguration { Frequency = 4000, Type = FilterType.Peak },
        new EqBandConfiguration { Frequency = 12000, Type = FilterType.HighShelf },
    ];
}

public sealed class RouterConfiguration
{
    public AudioSourceConfiguration Source { get; set; } = new();

    public SurroundConfiguration Surround { get; set; } = new();

    public List<OutputDeviceConfiguration> Outputs { get; set; } = [];

    public bool EnableAutoSync { get; set; }

    public DateTimeOffset LastSavedAt { get; set; } = DateTimeOffset.UtcNow;

    public string Notes { get; set; } = string.Empty;

    public static RouterConfiguration CreateDefault() =>
        new()
        {
            Outputs =
            [
                new OutputDeviceConfiguration(),
            ],
        };
}

public sealed class EngineOutputStatus
{
    public string DeviceId { get; set; } = string.Empty;

    public string FriendlyName { get; set; } = string.Empty;

    public int BufferedFrames { get; set; }

    public int TargetBufferedFrames { get; set; }

    public int Underruns { get; set; }

    public double DelayMilliseconds { get; set; }

    public double ResampleRatio { get; set; } = 1.0;

    public double BufferedMilliseconds { get; set; }

    public OutputRuntimeState RuntimeState { get; set; } = OutputRuntimeState.Requested;

    public string ErrorMessage { get; set; } = string.Empty;
}

public sealed class EngineStatus
{
    public bool IsRunning { get; set; }

    public RouterLifecycleState RouterState { get; set; } = RouterLifecycleState.Stopped;

    public string Message { get; set; } = string.Empty;

    public AudioSourceDescriptor? Source { get; set; }

    public List<EngineOutputStatus> Outputs { get; set; } = [];

    public long CaptureFramesReceived { get; set; }

    public string LastErrorMessage { get; set; } = string.Empty;

    public List<string> RecentEvents { get; set; } = [];

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class ApplyConfigurationResult
{
    public ApplyConfigurationOutcome Outcome { get; set; } = ApplyConfigurationOutcome.NotRunning;

    public string Message { get; set; } = string.Empty;
}

public sealed class AudioFrameEventArgs : EventArgs
{
    public AudioFrameEventArgs(float[] samples, int channelCount, long capturePositionFrames, WaveFormat waveFormat)
    {
        Samples = samples;
        ChannelCount = channelCount;
        CapturePositionFrames = capturePositionFrames;
        WaveFormat = waveFormat;
    }

    public float[] Samples { get; }

    public int ChannelCount { get; }

    public long CapturePositionFrames { get; }

    public WaveFormat WaveFormat { get; }
}
