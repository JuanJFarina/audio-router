using AudioRouter.Core.Capture;
using AudioRouter.Core.Models;
using AudioRouter.Core.Output;
using AudioRouter.Core.Routing;

namespace AudioRouter.Core.Engine;

public sealed class AudioEngine : IDisposable
{
    private const int MaxRecentEvents = 40;
    private readonly object _statusGate = new();
    private readonly SemaphoreSlim _lifecycleSemaphore = new(1, 1);
    private readonly DeviceEnumerator _deviceEnumerator = new();
    private readonly Queue<string> _recentEvents = new();
    private RouterLifecycleState _routerState = RouterLifecycleState.Stopped;
    private string _statusMessage = "Router stopped.";
    private string _lastErrorMessage = string.Empty;
    private RouterSession? _session;

    public RouterConfiguration? CurrentConfiguration { get; private set; }

    public IReadOnlyList<AudioDeviceInfo> GetCaptureDevices() => _deviceEnumerator.GetCaptureDevices();

    public IReadOnlyList<AudioDeviceInfo> GetRenderDevices() => _deviceEnumerator.GetRenderDevices();

    public IReadOnlyList<string> GetCapabilityWarnings(IEnumerable<AudioDeviceInfo> outputs) =>
        _deviceEnumerator.GetCapabilityWarnings(outputs);

    public EngineStatus GetStatus()
    {
        RouterSession? session;
        RouterLifecycleState routerState;
        string statusMessage;
        string lastErrorMessage;
        List<string> recentEvents;

        lock (_statusGate)
        {
            session = _session;
            routerState = _routerState;
            statusMessage = _statusMessage;
            lastErrorMessage = _lastErrorMessage;
            recentEvents = [.. _recentEvents];
        }

        var outputs = session?.Outputs.Select(output => output.Stream.GetStatus()).ToList() ?? [];

        return new EngineStatus
        {
            IsRunning = routerState == RouterLifecycleState.Running,
            RouterState = routerState,
            Message = statusMessage,
            Source = session?.Source.Descriptor,
            Outputs = outputs,
            CaptureFramesReceived = session?.CaptureFramesReceived ?? 0,
            LastErrorMessage = lastErrorMessage,
            RecentEvents = recentEvents,
            UpdatedAt = DateTimeOffset.UtcNow,
        };
    }

    public async Task StartAsync(RouterConfiguration configuration, CancellationToken cancellationToken = default)
    {
        await _lifecycleSemaphore.WaitAsync(cancellationToken).ConfigureAwait(false);

        RouterSession? session = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (_routerState is RouterLifecycleState.Starting or RouterLifecycleState.Stopping)
            {
                throw new InvalidOperationException("The router is already transitioning. Wait for the current start/stop operation to finish.");
            }

            if (_routerState == RouterLifecycleState.Running)
            {
                throw new InvalidOperationException("The router is already running.");
            }

            session = BuildSession(configuration);

            lock (_statusGate)
            {
                _session = session;
                _routerState = RouterLifecycleState.Starting;
                _statusMessage = $"Starting router from '{session.Source.Descriptor.FriendlyName}'...";
                _lastErrorMessage = string.Empty;
                CurrentConfiguration = configuration;
            }

            RecordEvent($"Starting router using {session.Source.Descriptor.FriendlyName} ({configuration.Source.Mode}).");

            session.MarkOutputsWaitingForSource();
            session.Source.Start();
            RecordEvent($"Capture started on {session.Source.Descriptor.FriendlyName}.");

            var warmedUp = await session
                .WaitForWarmupAsync(TimeSpan.FromMilliseconds(AudioFormat.SourceStartupTimeoutMilliseconds), cancellationToken)
                .ConfigureAwait(false);

            if (!warmedUp)
            {
                throw new InvalidOperationException(
                    $"No source audio was detected on '{session.Source.Descriptor.FriendlyName}'. Start playback on that device and try again.");
            }

            RecordEvent($"Captured {session.CaptureFramesReceived} warm-up frame(s); starting {session.Outputs.Count} output(s).");

            foreach (var output in session.Outputs)
            {
                await output.Stream.StartAsync(cancellationToken).ConfigureAwait(false);
                RecordEvent($"Output running: {output.Stream.FriendlyName}.");
            }

            if (configuration.EnableAutoSync && session.Outputs.Count > 1)
            {
                session.SyncController.Start();
                RecordEvent("Automatic output sync enabled.");
            }
            else if (session.Outputs.Count > 1)
            {
                RecordEvent("Automatic output sync is disabled for stability.");
            }

            lock (_statusGate)
            {
                _routerState = RouterLifecycleState.Running;
                _statusMessage = $"Routing from '{session.Source.Descriptor.FriendlyName}' to {session.Outputs.Count} output(s).";
                _lastErrorMessage = string.Empty;
                CurrentConfiguration = configuration;
            }
        }
        catch (Exception exception)
        {
            RecordEvent($"Start failed: {exception.Message}");
            if (session is not null)
            {
                await DisposeSessionAsync(session).ConfigureAwait(false);
            }

            lock (_statusGate)
            {
                if (ReferenceEquals(_session, session))
                {
                    _session = null;
                }

                CurrentConfiguration = null;
                _routerState = RouterLifecycleState.Faulted;
                _statusMessage = exception.Message;
                _lastErrorMessage = exception.Message;
            }

            throw;
        }
        finally
        {
            _lifecycleSemaphore.Release();
        }
    }

    public async Task StopAsync()
    {
        await _lifecycleSemaphore.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_session is null && _routerState == RouterLifecycleState.Stopped)
            {
                return;
            }

            var session = _session;
            if (session is null)
            {
                lock (_statusGate)
                {
                    _routerState = RouterLifecycleState.Stopped;
                    _statusMessage = "Routing stopped.";
                    _lastErrorMessage = string.Empty;
                    CurrentConfiguration = null;
                }

                return;
            }

            lock (_statusGate)
            {
                _routerState = RouterLifecycleState.Stopping;
                _statusMessage = "Stopping router...";
                _lastErrorMessage = string.Empty;
            }

            RecordEvent("Stopping router.");
            await DisposeSessionAsync(session).ConfigureAwait(false);

            lock (_statusGate)
            {
                if (ReferenceEquals(_session, session))
                {
                    _session = null;
                }

                CurrentConfiguration = null;
                _routerState = RouterLifecycleState.Stopped;
                _statusMessage = "Routing stopped.";
                _lastErrorMessage = string.Empty;
            }

            RecordEvent("Router stopped.");
        }
        catch (Exception exception)
        {
            lock (_statusGate)
            {
                _session = null;
                CurrentConfiguration = null;
                _routerState = RouterLifecycleState.Faulted;
                _statusMessage = exception.Message;
                _lastErrorMessage = exception.Message;
            }

            RecordEvent($"Stop failed: {exception.Message}");
            throw;
        }
        finally
        {
            _lifecycleSemaphore.Release();
        }
    }

    public async Task<ApplyConfigurationResult> ApplyConfigurationAsync(
        RouterConfiguration configuration,
        CancellationToken cancellationToken = default)
    {
        await _lifecycleSemaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_routerState != RouterLifecycleState.Running || _session is null)
            {
                return new ApplyConfigurationResult
                {
                    Outcome = ApplyConfigurationOutcome.NotRunning,
                    Message = "The router is not running.",
                };
            }

            if (HasStructuralChanges(_session.Configuration, configuration))
            {
                return new ApplyConfigurationResult
                {
                    Outcome = ApplyConfigurationOutcome.RestartRequired,
                    Message = "Source and device topology changes still require a restart. Gain, delay, EQ, matrix, and surround preset changes can be applied live.",
                };
            }

            foreach (var sessionOutput in _session.Outputs)
            {
                var updatedConfiguration = configuration.Outputs.First(output =>
                    string.Equals(output.DeviceId, sessionOutput.Configuration.DeviceId, StringComparison.OrdinalIgnoreCase));

                sessionOutput.Configuration = updatedConfiguration;
                sessionOutput.Stream.ApplyConfiguration(updatedConfiguration, configuration.Surround);
            }

            _session.Configuration = configuration;

            lock (_statusGate)
            {
                CurrentConfiguration = configuration;
                _statusMessage = "Applied live configuration changes.";
                _lastErrorMessage = string.Empty;
            }

            RecordEvent("Applied live configuration changes.");

            return new ApplyConfigurationResult
            {
                Outcome = ApplyConfigurationOutcome.Applied,
                Message = "Applied live configuration changes.",
            };
        }
        finally
        {
            _lifecycleSemaphore.Release();
        }
    }

    public void Dispose()
    {
        StopAsync().GetAwaiter().GetResult();
        _deviceEnumerator.Dispose();
        _lifecycleSemaphore.Dispose();
        GC.SuppressFinalize(this);
    }

    private static IAudioSource CreateSource(AudioIngressMode mode, AudioDeviceInfo sourceInfo) =>
        mode switch
        {
            AudioIngressMode.VirtualPlayback => new VirtualPlaybackSource(sourceInfo),
            _ => new LoopbackCaptureSource(sourceInfo),
        };

    private RouterSession BuildSession(RouterConfiguration configuration)
    {
        var enabledOutputs = configuration.Outputs.Where(output => output.IsEnabled).ToList();
        if (enabledOutputs.Count == 0)
        {
            throw new InvalidOperationException("At least one enabled output device is required.");
        }

        var sourceInfo = ResolveSourceDevice(configuration.Source);
        if (configuration.Source.Mode == AudioIngressMode.Loopback &&
            enabledOutputs.Any(output => string.Equals(output.DeviceId, sourceInfo.Id, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException(
                "The selected loopback source cannot also be used as a routed output. Choose a different output device.");
        }

        var sourceChannelCount = Math.Max(1, configuration.Source.ChannelCount > 0 ? configuration.Source.ChannelCount : sourceInfo.ChannelCount);
        var sourceBuffer = new CircularBuffer(AudioFormat.SampleRate * 10, sourceChannelCount);
        var source = CreateSource(configuration.Source.Mode, sourceInfo);
        var sessionOutputs = new List<SessionOutput>();

        foreach (var outputConfiguration in enabledOutputs)
        {
            if (string.IsNullOrWhiteSpace(outputConfiguration.DeviceId))
            {
                throw new InvalidOperationException("Each enabled output must have a selected device.");
            }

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

            var pipeline = new AudioPipeline(sourceBuffer, sourceChannelCount, outputConfiguration, configuration.Surround);
            var outputStream = new DeviceOutputStream(renderDevice, pipeline, outputConfiguration.DelayMilliseconds);
            sessionOutputs.Add(new SessionOutput(outputConfiguration, outputStream));
        }

        return new RouterSession(
            configuration,
            source,
            sourceBuffer,
            sessionOutputs,
            AudioFormat.MillisecondsToFrames(AudioFormat.StartupWarmupMilliseconds));
    }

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

    private bool HasStructuralChanges(RouterConfiguration currentConfiguration, RouterConfiguration newConfiguration)
    {
        if (currentConfiguration.Source.Mode != newConfiguration.Source.Mode ||
            !string.Equals(currentConfiguration.Source.DeviceId, newConfiguration.Source.DeviceId, StringComparison.OrdinalIgnoreCase) ||
            currentConfiguration.Source.ChannelCount != newConfiguration.Source.ChannelCount ||
            currentConfiguration.EnableAutoSync != newConfiguration.EnableAutoSync)
        {
            return true;
        }

        var currentOutputs = currentConfiguration.Outputs
            .Where(output => output.IsEnabled)
            .OrderBy(output => output.DeviceId, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var newOutputs = newConfiguration.Outputs
            .Where(output => output.IsEnabled)
            .OrderBy(output => output.DeviceId, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (currentOutputs.Count != newOutputs.Count)
        {
            return true;
        }

        for (var index = 0; index < currentOutputs.Count; index++)
        {
            if (!string.Equals(currentOutputs[index].DeviceId, newOutputs[index].DeviceId, StringComparison.OrdinalIgnoreCase) ||
                currentOutputs[index].OutputChannelCount != newOutputs[index].OutputChannelCount)
            {
                return true;
            }
        }

        return false;
    }

    private async Task DisposeSessionAsync(RouterSession session)
    {
        await session.StopAsync().ConfigureAwait(false);
    }

    private void RecordEvent(string message)
    {
        var entry = $"[{DateTime.Now:HH:mm:ss}] {message}";
        lock (_statusGate)
        {
            _recentEvents.Enqueue(entry);
            while (_recentEvents.Count > MaxRecentEvents)
            {
                _recentEvents.Dequeue();
            }
        }
    }

    private sealed class SessionOutput
    {
        public SessionOutput(OutputDeviceConfiguration configuration, DeviceOutputStream stream)
        {
            Configuration = configuration;
            Stream = stream;
        }

        public OutputDeviceConfiguration Configuration { get; set; }

        public DeviceOutputStream Stream { get; }
    }

    private sealed class RouterSession
    {
        private readonly TaskCompletionSource<bool> _warmupCompletion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly int _warmupFramesRequired;
        private long _captureFramesReceived;
        private int _firstFrameObserved;

        public RouterSession(
            RouterConfiguration configuration,
            IAudioSource source,
            CircularBuffer sourceBuffer,
            List<SessionOutput> outputs,
            int warmupFramesRequired)
        {
            Configuration = configuration;
            Source = source;
            SourceBuffer = sourceBuffer;
            Outputs = outputs;
            SyncController = new SyncController();
            _warmupFramesRequired = warmupFramesRequired;

            foreach (var output in outputs)
            {
                SyncController.RegisterOutput(output.Stream);
            }

            SourceAudioHandler = OnSourceAudioAvailable;
            Source.AudioAvailable += SourceAudioHandler;
        }

        public RouterConfiguration Configuration { get; set; }

        public IAudioSource Source { get; }

        public CircularBuffer SourceBuffer { get; }

        public List<SessionOutput> Outputs { get; }

        public SyncController SyncController { get; }

        public long CaptureFramesReceived => Interlocked.Read(ref _captureFramesReceived);

        public EventHandler<AudioFrameEventArgs> SourceAudioHandler { get; }

        public void MarkOutputsWaitingForSource()
        {
            foreach (var output in Outputs)
            {
                output.Stream.MarkWaitingForSource();
            }
        }

        public async Task<bool> WaitForWarmupAsync(TimeSpan timeout, CancellationToken cancellationToken)
        {
            if (CaptureFramesReceived >= _warmupFramesRequired)
            {
                return true;
            }

            using var timeoutCancellation = new CancellationTokenSource(timeout);
            using var linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCancellation.Token);

            try
            {
                await _warmupCompletion.Task.WaitAsync(linkedCancellation.Token).ConfigureAwait(false);
                return true;
            }
            catch (OperationCanceledException) when (timeoutCancellation.IsCancellationRequested)
            {
                return false;
            }
        }

        public async Task StopAsync()
        {
            List<Exception>? exceptions = null;

            SyncController.ClearOutputs();

            try
            {
                await SyncController.StopAsync().ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                exceptions ??= [];
                exceptions.Add(exception);
            }

            foreach (var output in Outputs)
            {
                try
                {
                    await output.Stream.StopAsync().ConfigureAwait(false);
                }
                catch (Exception exception)
                {
                    exceptions ??= [];
                    exceptions.Add(exception);
                }
                finally
                {
                    output.Stream.Dispose();
                }
            }

            Source.AudioAvailable -= SourceAudioHandler;

            try
            {
                Source.Stop();
            }
            catch (Exception exception)
            {
                exceptions ??= [];
                exceptions.Add(exception);
            }
            finally
            {
                Source.Dispose();
            }

            if (exceptions is not null && exceptions.Count > 0)
            {
                throw new AggregateException(exceptions);
            }
        }

        private void OnSourceAudioAvailable(object? sender, AudioFrameEventArgs eventArgs)
        {
            SourceBuffer.Write(eventArgs.Samples);
            var frames = eventArgs.Samples.Length / Math.Max(1, eventArgs.ChannelCount);
            var totalFrames = Interlocked.Add(ref _captureFramesReceived, frames);

            Interlocked.Exchange(ref _firstFrameObserved, 1);

            if (totalFrames >= _warmupFramesRequired)
            {
                _warmupCompletion.TrySetResult(true);
            }
        }
    }
}
