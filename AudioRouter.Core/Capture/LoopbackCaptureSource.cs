using AudioRouter.Core.Models;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace AudioRouter.Core.Capture;

public sealed class LoopbackCaptureSource : CaptureSourceBase
{
    private readonly string _deviceId;

    public LoopbackCaptureSource(AudioDeviceInfo deviceInfo)
        : base(
            new AudioSourceDescriptor
            {
                DeviceId = deviceInfo.Id,
                FriendlyName = deviceInfo.FriendlyName,
                Mode = AudioIngressMode.Loopback,
                ChannelCount = deviceInfo.ChannelCount,
            })
    {
        _deviceId = deviceInfo.Id;
    }

    protected override IWaveIn CreateCapture()
    {
        using var enumerator = new MMDeviceEnumerator();
        var device = string.IsNullOrWhiteSpace(_deviceId)
            ? enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia)
            : enumerator.GetDevice(_deviceId);

        Descriptor = new AudioSourceDescriptor
        {
            DeviceId = device.ID,
            FriendlyName = device.FriendlyName,
            Mode = AudioIngressMode.Loopback,
            ChannelCount = device.AudioClient.MixFormat.Channels,
        };

        return new WasapiLoopbackCapture(device);
    }
}
