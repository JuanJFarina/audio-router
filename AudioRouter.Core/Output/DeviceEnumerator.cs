using AudioRouter.Core.Models;
using NAudio.CoreAudioApi;

namespace AudioRouter.Core.Output;

public sealed class DeviceEnumerator : IDisposable
{
    private readonly MMDeviceEnumerator _enumerator = new();

    public IReadOnlyList<AudioDeviceInfo> GetCaptureDevices() => Enumerate(DataFlow.Capture);

    public IReadOnlyList<AudioDeviceInfo> GetRenderDevices() => Enumerate(DataFlow.Render);

    public AudioDeviceInfo? FindDevice(string deviceId, DataFlow flow) =>
        Enumerate(flow).FirstOrDefault(device => string.Equals(device.Id, deviceId, StringComparison.OrdinalIgnoreCase));

    public IReadOnlyList<string> GetCapabilityWarnings(IEnumerable<AudioDeviceInfo> outputs)
    {
        var outputList = outputs.ToList();
        var warnings = new List<string>();
        var bluetoothCount = outputList.Count(device => device.IsBluetooth);

        if (bluetoothCount >= 2)
        {
            warnings.Add("Multiple Bluetooth sinks are driver-dependent on Windows; validate your adapter before relying on more than 2 simultaneous speakers.");
        }

        if (bluetoothCount >= 3)
        {
            warnings.Add("Three Bluetooth outputs usually require a second adapter or especially capable chipset/driver combination.");
        }

        if (outputList.Count == 0)
        {
            warnings.Add("Select at least one active render endpoint to start routing.");
        }

        return warnings;
    }

    public void Dispose()
    {
        _enumerator.Dispose();
        GC.SuppressFinalize(this);
    }

    private IReadOnlyList<AudioDeviceInfo> Enumerate(DataFlow flow)
    {
        var defaultId = TryGetDefaultDeviceId(flow);
        var devices = _enumerator
            .EnumerateAudioEndPoints(flow, DeviceState.Active)
            .Select(device => CreateDeviceInfo(device, defaultId))
            .OrderByDescending(device => device.IsDefault)
            .ThenBy(device => device.FriendlyName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return devices;
    }

    private static AudioDeviceInfo CreateDeviceInfo(MMDevice device, string? defaultId)
    {
        var mixFormat = device.AudioClient.MixFormat;
        var friendlyName = device.FriendlyName;

        return new AudioDeviceInfo
        {
            Id = device.ID,
            FriendlyName = friendlyName,
            Flow = device.DataFlow,
            State = device.State.ToString(),
            IsDefault = string.Equals(device.ID, defaultId, StringComparison.OrdinalIgnoreCase),
            IsBluetooth =
                friendlyName.Contains("Bluetooth", StringComparison.OrdinalIgnoreCase) ||
                device.ID.Contains("BTH", StringComparison.OrdinalIgnoreCase) ||
                device.ID.Contains("Bluetooth", StringComparison.OrdinalIgnoreCase),
            ChannelCount = mixFormat.Channels,
            SampleRate = mixFormat.SampleRate,
        };
    }

    private string? TryGetDefaultDeviceId(DataFlow flow)
    {
        try
        {
            return _enumerator.GetDefaultAudioEndpoint(flow, Role.Multimedia).ID;
        }
        catch
        {
            return null;
        }
    }
}
