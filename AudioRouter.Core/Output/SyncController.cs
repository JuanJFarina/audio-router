using AudioRouter.Core.Engine;

namespace AudioRouter.Core.Output;

public sealed class SyncController : IDisposable
{
    private readonly object _gate = new();
    private readonly List<DeviceOutputStream> _outputs = [];
    private CancellationTokenSource? _cancellationTokenSource;
    private Task? _monitorTask;

    public void RegisterOutput(DeviceOutputStream output)
    {
        lock (_gate)
        {
            _outputs.Add(output);
        }
    }

    public void ClearOutputs()
    {
        lock (_gate)
        {
            _outputs.Clear();
        }
    }

    public void Start()
    {
        if (_monitorTask is not null)
        {
            return;
        }

        _cancellationTokenSource = new CancellationTokenSource();
        _monitorTask = Task.Run(() => MonitorAsync(_cancellationTokenSource.Token));
    }

    public void Stop()
    {
        _cancellationTokenSource?.Cancel();

        try
        {
            _monitorTask?.Wait(TimeSpan.FromSeconds(1));
        }
        catch
        {
            // Ignore cancellation during shutdown.
        }

        _monitorTask = null;
        _cancellationTokenSource?.Dispose();
        _cancellationTokenSource = null;
    }

    public void Dispose()
    {
        Stop();
        GC.SuppressFinalize(this);
    }

    private async Task MonitorAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            List<DeviceOutputStream> snapshot;
            lock (_gate)
            {
                snapshot = [.. _outputs];
            }

            if (snapshot.Count > 1)
            {
                var averageBufferedFrames = snapshot.Average(output => output.BufferedFrames);

                foreach (var output in snapshot)
                {
                    var errorFrames = output.BufferedFrames - averageBufferedFrames;
                    var normalizedError = errorFrames / Math.Max(1.0, output.TargetBufferedFrames);
                    var correction = Math.Clamp(normalizedError * 0.01, -0.001, 0.001);
                    output.UpdateResampleRatio(1.0 + correction);
                }
            }

            await Task.Delay(AudioFormat.SyncIntervalMilliseconds, cancellationToken).ConfigureAwait(false);
        }
    }
}
