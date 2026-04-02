using AudioRouter.Core.Engine;
using AudioRouter.Core.Models;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace AudioRouter.Core.Capture;

public sealed class VirtualPlaybackSource : CaptureSourceBase
{
    private readonly string _deviceId;

    public VirtualPlaybackSource(AudioDeviceInfo deviceInfo)
        : base(
            new AudioSourceDescriptor
            {
                DeviceId = deviceInfo.Id,
                FriendlyName = deviceInfo.FriendlyName,
                Mode = AudioIngressMode.VirtualPlayback,
                ChannelCount = deviceInfo.ChannelCount,
            })
    {
        _deviceId = deviceInfo.Id;
    }

    protected override IWaveIn CreateCapture()
    {
        using var enumerator = new MMDeviceEnumerator();
        var device = string.IsNullOrWhiteSpace(_deviceId)
            ? enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Multimedia)
            : enumerator.GetDevice(_deviceId);

        Descriptor = new AudioSourceDescriptor
        {
            DeviceId = device.ID,
            FriendlyName = device.FriendlyName,
            Mode = AudioIngressMode.VirtualPlayback,
            ChannelCount = device.AudioClient.MixFormat.Channels,
        };

        return new WasapiCapture(device, useEventSync: true, AudioFormat.CaptureBufferMilliseconds);
    }
}
