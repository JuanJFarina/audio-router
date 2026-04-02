using AudioRouter.Core.Models;

namespace AudioRouter.Core.Capture;

public interface IAudioSource : IDisposable
{
    event EventHandler<AudioFrameEventArgs>? AudioAvailable;

    AudioSourceDescriptor Descriptor { get; }

    bool IsRunning { get; }

    void Start();

    void Stop();
}
