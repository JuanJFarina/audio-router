using AudioRouter.Core.Engine;
using AudioRouter.Core.Models;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace AudioRouter.Core.Output;

public sealed class DeviceOutputStream : IDisposable
{
    private readonly AudioDeviceInfo _deviceInfo;
    private readonly AudioPipeline _pipeline;
    private readonly CancellationTokenSource _cancellationTokenSource = new();
    private readonly BufferedWaveProvider _bufferedProvider;
    private readonly WaveFormat _waveFormat;
    private readonly int _targetBufferedFrames;
    private readonly int _bytesPerFrame;
    private WasapiOut? _output;
    private Task? _pumpTask;

    public DeviceOutputStream(AudioDeviceInfo deviceInfo, AudioPipeline pipeline, double delayMilliseconds)
    {
        _deviceInfo = deviceInfo;
        _pipeline = pipeline;
        DelayMilliseconds = delayMilliseconds;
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

    public double DelayMilliseconds { get; }

    public int UnderrunCount { get; private set; }

    public int TargetBufferedFrames => _targetBufferedFrames;

    public int BufferedFrames => _bufferedProvider.BufferedBytes / _bytesPerFrame;

    public double ResampleRatio => _pipeline.CurrentResampleRatio;

    public void Start()
    {
        using var enumerator = new MMDeviceEnumerator();
        var device = enumerator.GetDevice(_deviceInfo.Id);

        _output = new WasapiOut(device, AudioClientShareMode.Shared, useEventSync: true, AudioFormat.RenderLatencyMilliseconds);
        _output.Init(_bufferedProvider);
        _pipeline.ResetToLivePosition();
        FillBuffer(_targetBufferedFrames);
        _output.Play();
        _pumpTask = Task.Run(() => PumpLoopAsync(_cancellationTokenSource.Token));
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
        };

    public void Dispose()
    {
        _cancellationTokenSource.Cancel();

        try
        {
            _pumpTask?.Wait(TimeSpan.FromSeconds(1));
        }
        catch
        {
            // Ignore teardown errors during shutdown.
        }

        _output?.Stop();
        _output?.Dispose();
        _cancellationTokenSource.Dispose();
        GC.SuppressFinalize(this);
    }

    private async Task PumpLoopAsync(CancellationToken cancellationToken)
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

    private void FillBuffer(int framesToGenerate)
    {
        if (framesToGenerate <= 0)
        {
            return;
        }

        var samples = new float[framesToGenerate * _pipeline.OutputChannels];
        _pipeline.ReadNextFrames(samples);

        var bytes = new byte[samples.Length * sizeof(float)];
        Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
        _bufferedProvider.AddSamples(bytes, 0, bytes.Length);
    }
}
