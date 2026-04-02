using AudioRouter.Core.Models;
using NAudio.Wave;

namespace AudioRouter.Core.Capture;

public abstract class CaptureSourceBase : IAudioSource
{
    private long _capturePositionFrames;
    private IWaveIn? _capture;

    protected CaptureSourceBase(AudioSourceDescriptor descriptor)
    {
        Descriptor = descriptor;
    }

    public event EventHandler<AudioFrameEventArgs>? AudioAvailable;

    public AudioSourceDescriptor Descriptor { get; protected set; }

    public bool IsRunning { get; private set; }

    public void Start()
    {
        if (IsRunning)
        {
            return;
        }

        _capturePositionFrames = 0;
        _capture = CreateCapture();
        Descriptor.WaveFormat = _capture.WaveFormat;
        Descriptor.ChannelCount = _capture.WaveFormat.Channels;

        _capture.DataAvailable += OnDataAvailable;
        _capture.RecordingStopped += OnRecordingStopped;
        _capture.StartRecording();
        IsRunning = true;
    }

    public void Stop()
    {
        if (_capture is null)
        {
            return;
        }

        _capture.StopRecording();
    }

    public void Dispose()
    {
        CleanupCapture();
        GC.SuppressFinalize(this);
    }

    protected abstract IWaveIn CreateCapture();

    protected virtual void OnCaptureStopped(StoppedEventArgs args)
    {
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs eventArgs)
    {
        if (_capture is null)
        {
            return;
        }

        var samples = AudioSampleConverter.ToFloatBuffer(eventArgs.Buffer, eventArgs.BytesRecorded, _capture.WaveFormat);
        var frames = samples.Length / Math.Max(1, _capture.WaveFormat.Channels);
        _capturePositionFrames += frames;

        AudioAvailable?.Invoke(
            this,
            new AudioFrameEventArgs(samples, _capture.WaveFormat.Channels, _capturePositionFrames, _capture.WaveFormat));
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs eventArgs)
    {
        OnCaptureStopped(eventArgs);
        CleanupCapture();
        IsRunning = false;
    }

    private void CleanupCapture()
    {
        if (_capture is null)
        {
            return;
        }

        _capture.DataAvailable -= OnDataAvailable;
        _capture.RecordingStopped -= OnRecordingStopped;
        _capture.Dispose();
        _capture = null;
    }
}
