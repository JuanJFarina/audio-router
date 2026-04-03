using AudioRouter.Core.Engine;
using AudioRouter.Core.Models;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace AudioRouter.Core.Output;

public sealed class DeviceOutputStream : IDisposable
{
    private readonly object _stateGate = new();
    private readonly AudioDeviceInfo _deviceInfo;
    private readonly AudioPipeline _pipeline;
    private readonly CancellationTokenSource _cancellationTokenSource = new();
    private readonly BufferedWaveProvider _bufferedProvider;
    private readonly WaveFormat _waveFormat;
    private readonly int _targetBufferedFrames;
    private readonly int _bytesPerFrame;
    private WasapiOut? _output;
    private Task? _pumpTask;
    private float[] _sampleBuffer = [];
    private byte[] _byteBuffer = [];
    private double _delayMilliseconds;
    private OutputRuntimeState _runtimeState = OutputRuntimeState.Requested;
    private string _errorMessage = string.Empty;
    private bool _hasStarted;
    private bool _isDisposed;

    public DeviceOutputStream(AudioDeviceInfo deviceInfo, AudioPipeline pipeline, double delayMilliseconds)
    {
        _deviceInfo = deviceInfo;
        _pipeline = pipeline;
        _delayMilliseconds = delayMilliseconds;
        _waveFormat = AudioFormat.CreateEngineWaveFormat(pipeline.OutputChannels);
        _bufferedProvider = new BufferedWaveProvider(_waveFormat)
        {
            BufferDuration = TimeSpan.FromMilliseconds(500),
            DiscardOnBufferOverflow = true,
            ReadFully = true,
        };
        _targetBufferedFrames = AudioFormat.MillisecondsToFrames(AudioFormat.TargetBufferedMilliseconds);
        _bytesPerFrame = _waveFormat.BlockAlign;
    }

    public string DeviceId => _deviceInfo.Id;

    public string FriendlyName => _deviceInfo.FriendlyName;

    public double DelayMilliseconds
    {
        get
        {
            lock (_stateGate)
            {
                return _delayMilliseconds;
            }
        }
    }

    public int UnderrunCount { get; private set; }

    public int TargetBufferedFrames => _targetBufferedFrames;

    public int BufferedFrames => _bufferedProvider.BufferedBytes / _bytesPerFrame;

    public double BufferedMilliseconds => (BufferedFrames * 1000.0) / _waveFormat.SampleRate;

    public double ResampleRatio => _pipeline.CurrentResampleRatio;

    public OutputRuntimeState RuntimeState
    {
        get
        {
            lock (_stateGate)
            {
                return _runtimeState;
            }
        }
    }

    public string ErrorMessage
    {
        get
        {
            lock (_stateGate)
            {
                return _errorMessage;
            }
        }
    }

    public void MarkWaitingForSource() => SetState(OutputRuntimeState.WaitingForSource);

    public void ApplyConfiguration(OutputDeviceConfiguration outputConfiguration, SurroundConfiguration surroundConfiguration)
    {
        _pipeline.Update(outputConfiguration, surroundConfiguration);

        lock (_stateGate)
        {
            _delayMilliseconds = outputConfiguration.DelayMilliseconds;
        }
    }

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (_stateGate)
        {
            if (_isDisposed)
            {
                throw new ObjectDisposedException(nameof(DeviceOutputStream));
            }

            if (_hasStarted)
            {
                return;
            }

            _hasStarted = true;
        }

        SetState(OutputRuntimeState.Starting);

        using var enumerator = new MMDeviceEnumerator();
        try
        {
            var device = enumerator.GetDevice(_deviceInfo.Id);

            _output = new WasapiOut(device, AudioClientShareMode.Shared, useEventSync: true, AudioFormat.RenderLatencyMilliseconds);
            _output.Init(_bufferedProvider);
            _pipeline.ResetToLivePosition();
            FillBuffer(_targetBufferedFrames);
            _output.Play();
            _pumpTask = Task.Run(() => PumpLoopAsync(_cancellationTokenSource.Token), CancellationToken.None);
            SetState(OutputRuntimeState.Running);
        }
        catch (Exception exception)
        {
            SetState(OutputRuntimeState.Failed, exception.Message);
            CleanupOutput();
            throw new InvalidOperationException($"Unable to start output '{FriendlyName}'.", exception);
        }
    }

    public void UpdateResampleRatio(double ratio) => _pipeline.SetResampleRatio(ratio);

    public EngineOutputStatus GetStatus() =>
        new()
        {
            DeviceId = DeviceId,
            FriendlyName = FriendlyName,
            BufferedFrames = BufferedFrames,
            TargetBufferedFrames = _targetBufferedFrames,
            Underruns = UnderrunCount,
            DelayMilliseconds = DelayMilliseconds,
            ResampleRatio = ResampleRatio,
            BufferedMilliseconds = BufferedMilliseconds,
            RuntimeState = RuntimeState,
            ErrorMessage = ErrorMessage,
        };

    public async Task StopAsync()
    {
        lock (_stateGate)
        {
            if (_isDisposed)
            {
                return;
            }
        }

        SetState(OutputRuntimeState.Stopping);
        _cancellationTokenSource.Cancel();

        if (_pumpTask is not null)
        {
            try
            {
                await _pumpTask.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Expected during shutdown.
            }
            catch (TimeoutException)
            {
                SetState(OutputRuntimeState.Failed, $"Timed out while stopping '{FriendlyName}'.");
            }
            catch (Exception exception)
            {
                SetState(OutputRuntimeState.Failed, exception.Message);
            }
        }

        CleanupOutput();
        SetState(OutputRuntimeState.Stopped);
    }

    private async Task PumpLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var bufferedFrames = BufferedFrames;

                if (bufferedFrames < (_targetBufferedFrames / 4))
                {
                    UnderrunCount++;
                }

                var framesNeeded = _targetBufferedFrames - bufferedFrames;
                if (framesNeeded > 0)
                {
                    FillBuffer(Math.Max(framesNeeded, AudioFormat.MillisecondsToFrames(AudioFormat.OutputPumpMilliseconds)));
                }

                await Task.Delay(AudioFormat.OutputPumpMilliseconds, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Expected during shutdown.
        }
        catch (Exception exception)
        {
            SetState(OutputRuntimeState.Failed, exception.Message);
        }
    }

    private void FillBuffer(int framesToGenerate)
    {
        if (framesToGenerate <= 0)
        {
            return;
        }

        var sampleCount = framesToGenerate * _pipeline.OutputChannels;
        EnsureScratchCapacity(sampleCount);
        _pipeline.ReadNextFrames(_sampleBuffer.AsSpan(0, sampleCount));

        var byteCount = sampleCount * sizeof(float);
        Buffer.BlockCopy(_sampleBuffer, 0, _byteBuffer, 0, byteCount);
        _bufferedProvider.AddSamples(_byteBuffer, 0, byteCount);
    }

    public void Dispose()
    {
        lock (_stateGate)
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;
        }

        _cancellationTokenSource.Cancel();
        CleanupOutput();
        _cancellationTokenSource.Dispose();
        GC.SuppressFinalize(this);
    }

    private void EnsureScratchCapacity(int sampleCount)
    {
        if (_sampleBuffer.Length < sampleCount)
        {
            _sampleBuffer = new float[sampleCount];
        }

        var byteCount = sampleCount * sizeof(float);
        if (_byteBuffer.Length < byteCount)
        {
            _byteBuffer = new byte[byteCount];
        }
    }

    private void CleanupOutput()
    {
        try
        {
            _output?.Stop();
        }
        catch
        {
            // Device shutdown can throw if the endpoint is already gone.
        }
        finally
        {
            _output?.Dispose();
            _output = null;
        }
    }

    private void SetState(OutputRuntimeState runtimeState, string? errorMessage = null)
    {
        lock (_stateGate)
        {
            _runtimeState = runtimeState;

            if (errorMessage is not null)
            {
                _errorMessage = errorMessage;
            }
            else if (runtimeState is OutputRuntimeState.Running or OutputRuntimeState.Stopped or OutputRuntimeState.WaitingForSource)
            {
                _errorMessage = string.Empty;
            }
        }
    }
}
