using AudioRouter.Core.Capture;
using AudioRouter.Core.Models;
using AudioRouter.Core.Output;
using AudioRouter.Core.Routing;

namespace AudioRouter.Core.Engine;

public sealed class AudioEngine : IDisposable
{
    private readonly object _gate = new();
    private readonly DeviceEnumerator _deviceEnumerator = new();
    private readonly SyncController _syncController = new();
    private readonly List<DeviceOutputStream> _outputs = [];
    private CircularBuffer? _sourceBuffer;
    private IAudioSource? _source;

    public RouterConfiguration? CurrentConfiguration { get; private set; }

    public IReadOnlyList<AudioDeviceInfo> GetCaptureDevices() => _deviceEnumerator.GetCaptureDevices();

    public IReadOnlyList<AudioDeviceInfo> GetRenderDevices() => _deviceEnumerator.GetRenderDevices();

    public IReadOnlyList<string> GetCapabilityWarnings(IEnumerable<AudioDeviceInfo> outputs) =>
        _deviceEnumerator.GetCapabilityWarnings(outputs);

    public EngineStatus GetStatus()
    {
        lock (_gate)
        {
            return new EngineStatus
            {
                IsRunning = _source?.IsRunning == true,
                Message = _source?.IsRunning == true ? "Routing active" : "Router stopped",
                Source = _source?.Descriptor,
                Outputs = _outputs.Select(output => output.GetStatus()).ToList(),
                UpdatedAt = DateTimeOffset.UtcNow,
            };
        }
    }

    public Task StartAsync(RouterConfiguration configuration, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            StopCore();

            var enabledOutputs = configuration.Outputs.Where(output => output.IsEnabled).ToList();
            if (enabledOutputs.Count == 0)
            {
                throw new InvalidOperationException("At least one enabled output device is required.");
            }

            var sourceInfo = ResolveSourceDevice(configuration.Source);
            var sourceChannelCount = Math.Max(1, configuration.Source.ChannelCount > 0 ? configuration.Source.ChannelCount : sourceInfo.ChannelCount);
            _sourceBuffer = new CircularBuffer(AudioFormat.SampleRate * 10, sourceChannelCount);
            _source = CreateSource(configuration.Source.Mode, sourceInfo);
            _source.AudioAvailable += OnSourceAudioAvailable;

            foreach (var outputConfiguration in enabledOutputs)
            {
                var renderDevice = _deviceEnumerator.FindDevice(outputConfiguration.DeviceId, NAudio.CoreAudioApi.DataFlow.Render)
                    ?? throw new InvalidOperationException($"Output device '{outputConfiguration.FriendlyName}' is not available.");

                if (outputConfiguration.MatrixGains.Length != sourceChannelCount * outputConfiguration.OutputChannelCount)
                {
                    outputConfiguration.MatrixGains =
                        ChannelMapper.CreatePreset(
                                sourceChannelCount,
                                outputConfiguration.OutputChannelCount,
                                outputConfiguration.Role,
                                configuration.Surround)
                            .ToArray();
                }

                var pipeline = new AudioPipeline(_sourceBuffer, sourceChannelCount, outputConfiguration, configuration.Surround);
                var outputStream = new DeviceOutputStream(renderDevice, pipeline, outputConfiguration.DelayMilliseconds);
                _outputs.Add(outputStream);
                _syncController.RegisterOutput(outputStream);
            }

            try
            {
                _source.Start();

                foreach (var output in _outputs)
                {
                    output.Start();
                }

                _syncController.Start();
                CurrentConfiguration = configuration;
            }
            catch
            {
                StopCore();
                throw;
            }
        }

        return Task.CompletedTask;
    }

    public Task StopAsync()
    {
        lock (_gate)
        {
            StopCore();
        }

        return Task.CompletedTask;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            StopCore();
            _deviceEnumerator.Dispose();
            _syncController.Dispose();
        }

        GC.SuppressFinalize(this);
    }

    private static IAudioSource CreateSource(AudioIngressMode mode, AudioDeviceInfo sourceInfo) =>
        mode switch
        {
            AudioIngressMode.VirtualPlayback => new VirtualPlaybackSource(sourceInfo),
            _ => new LoopbackCaptureSource(sourceInfo),
        };

    private AudioDeviceInfo ResolveSourceDevice(AudioSourceConfiguration sourceConfiguration)
    {
        var flow = sourceConfiguration.Mode == AudioIngressMode.VirtualPlayback
            ? NAudio.CoreAudioApi.DataFlow.Capture
            : NAudio.CoreAudioApi.DataFlow.Render;

        var device = _deviceEnumerator.FindDevice(sourceConfiguration.DeviceId, flow);
        if (device is not null)
        {
            return device;
        }

        var fallback = flow == NAudio.CoreAudioApi.DataFlow.Capture
            ? GetCaptureDevices().FirstOrDefault()
            : GetRenderDevices().FirstOrDefault();

        return fallback ?? throw new InvalidOperationException("No compatible audio source device is available.");
    }

    private void OnSourceAudioAvailable(object? sender, AudioFrameEventArgs eventArgs)
    {
        CircularBuffer? buffer;
        lock (_gate)
        {
            buffer = _sourceBuffer;
        }

        buffer?.Write(eventArgs.Samples);
    }

    private void StopCore()
    {
        _syncController.Stop();
        _syncController.ClearOutputs();

        foreach (var output in _outputs)
        {
            output.Dispose();
        }

        _outputs.Clear();

        if (_source is not null)
        {
            _source.AudioAvailable -= OnSourceAudioAvailable;
            _source.Stop();
            _source.Dispose();
            _source = null;
        }

        _sourceBuffer = null;
        CurrentConfiguration = null;
    }
}
