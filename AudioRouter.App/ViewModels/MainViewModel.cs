using System.Collections.ObjectModel;
using System.Windows;
using AudioRouter.Core.Configuration;
using AudioRouter.Core.Engine;
using AudioRouter.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AudioRouter.App.ViewModels;

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly AudioEngine _engine = new();
    private readonly ConfigurationStore _configurationStore = new();
    private CancellationTokenSource? _statusLoopCancellationTokenSource;
    private bool _isRunning;
    private string _statusText = "Ready";

    public MainViewModel()
    {
        DeviceSelection = new DeviceSelectionViewModel();
        MixMatrix = new MixMatrixViewModel(DeviceSelection.Outputs);
        Equalizer = new EqualizerViewModel(DeviceSelection.Outputs);
        Surround = new SurroundViewModel(DeviceSelection.Outputs);

        RefreshDevicesCommand = new AsyncRelayCommand(RefreshDevicesAsync);
        LoadConfigurationCommand = new AsyncRelayCommand(LoadConfigurationAsync);
        SaveConfigurationCommand = new AsyncRelayCommand(SaveConfigurationAsync);
        StartCommand = new AsyncRelayCommand(StartAsync, CanStart);
        StopCommand = new AsyncRelayCommand(StopAsync, () => IsRunning);
        ApplyRecommendedPresetsCommand = new RelayCommand(ApplyRecommendedPresets);
    }

    public DeviceSelectionViewModel DeviceSelection { get; }

    public MixMatrixViewModel MixMatrix { get; }

    public EqualizerViewModel Equalizer { get; }

    public SurroundViewModel Surround { get; }

    public ObservableCollection<string> RuntimeOutputStatus { get; } = [];

    public IAsyncRelayCommand RefreshDevicesCommand { get; }

    public IAsyncRelayCommand LoadConfigurationCommand { get; }

    public IAsyncRelayCommand SaveConfigurationCommand { get; }

    public IAsyncRelayCommand StartCommand { get; }

    public IAsyncRelayCommand StopCommand { get; }

    public IRelayCommand ApplyRecommendedPresetsCommand { get; }

    public string ConfigurationPath => _configurationStore.FilePath;

    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (SetProperty(ref _isRunning, value))
            {
                StartCommand.NotifyCanExecuteChanged();
                StopCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public async Task InitializeAsync()
    {
        await RefreshDevicesAsync();
        await LoadConfigurationAsync();
    }

    public void Dispose()
    {
        StopStatusLoop();
        _engine.Dispose();
        GC.SuppressFinalize(this);
    }

    private bool CanStart() => !IsRunning;

    private async Task RefreshDevicesAsync()
    {
        try
        {
            await Task.Yield();

            var captureDevices = _engine.GetCaptureDevices();
            var renderDevices = _engine.GetRenderDevices();
            DeviceSelection.UpdateAvailableDevices(captureDevices, renderDevices);
            UpdateCapabilityWarnings();
            StatusText = $"Discovered {captureDevices.Count} capture path(s) and {renderDevices.Count} render endpoint(s).";
        }
        catch (Exception exception)
        {
            await ShowErrorAsync("Device refresh failed", exception);
        }
    }

    private async Task LoadConfigurationAsync()
    {
        try
        {
            var configuration = await _configurationStore.LoadAsync();

            await Application.Current.Dispatcher.InvokeAsync(() =>
            {
                Surround.ApplyConfiguration(configuration.Surround);
                DeviceSelection.ApplyConfiguration(configuration);
                UpdateCapabilityWarnings();
                StatusText = $"Loaded configuration from {ConfigurationPath}.";
            });
        }
        catch (Exception exception)
        {
            await ShowErrorAsync("Configuration load failed", exception);
        }
    }

    private async Task SaveConfigurationAsync()
    {
        try
        {
            var configuration = BuildConfiguration();
            await _configurationStore.SaveAsync(configuration);
            StatusText = $"Saved configuration to {ConfigurationPath}.";
        }
        catch (Exception exception)
        {
            await ShowErrorAsync("Configuration save failed", exception);
        }
    }

    private async Task StartAsync()
    {
        try
        {
            EnsureValidSelections();
            var configuration = BuildConfiguration();

            await _engine.StartAsync(configuration);
            IsRunning = true;
            StatusText = $"Routing started from {DeviceSelection.SelectedInputDevice?.FriendlyName ?? "default source"} to {configuration.Outputs.Count(output => output.IsEnabled)} output(s).";
            StartStatusLoop();
        }
        catch (Exception exception)
        {
            await ShowErrorAsync("Unable to start the router", exception);
        }
    }

    private async Task StopAsync()
    {
        try
        {
            StopStatusLoop();
            await _engine.StopAsync();
            RuntimeOutputStatus.Clear();
            IsRunning = false;
            StatusText = "Routing stopped.";
        }
        catch (Exception exception)
        {
            await ShowErrorAsync("Unable to stop the router cleanly", exception);
        }
    }

    private void ApplyRecommendedPresets()
    {
        var surroundConfiguration = Surround.BuildConfiguration();
        foreach (var output in DeviceSelection.Outputs)
        {
            output.ApplyRecommendedPreset(surroundConfiguration);
        }

        StatusText = "Applied recommended surround/matrix presets to all output routes.";
    }

    private RouterConfiguration BuildConfiguration() =>
        new()
        {
            Source = DeviceSelection.BuildSourceConfiguration(),
            Surround = Surround.BuildConfiguration(),
            Outputs = DeviceSelection.Outputs.Select(output => output.ToConfiguration()).ToList(),
            Notes = string.Join(Environment.NewLine, DeviceSelection.CapabilityWarnings),
        };

    private void EnsureValidSelections()
    {
        if (DeviceSelection.SelectedInputDevice is null)
        {
            throw new InvalidOperationException("Select an ingress source before starting the router.");
        }

        if (!DeviceSelection.Outputs.Any(output => output.IsEnabled && output.SelectedDevice is not null))
        {
            throw new InvalidOperationException("Select at least one enabled output device before starting the router.");
        }
    }

    private void UpdateCapabilityWarnings()
    {
        var selectedOutputs = DeviceSelection.Outputs
            .Where(output => output.IsEnabled)
            .Select(output => output.SelectedDevice)
            .OfType<AudioDeviceInfo>()
            .ToList();

        DeviceSelection.UpdateCapabilityWarnings(_engine.GetCapabilityWarnings(selectedOutputs));
    }

    private void StartStatusLoop()
    {
        StopStatusLoop();
        _statusLoopCancellationTokenSource = new CancellationTokenSource();
        _ = Task.Run(() => StatusLoopAsync(_statusLoopCancellationTokenSource.Token));
    }

    private void StopStatusLoop()
    {
        _statusLoopCancellationTokenSource?.Cancel();
        _statusLoopCancellationTokenSource?.Dispose();
        _statusLoopCancellationTokenSource = null;
    }

    private async Task StatusLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var status = _engine.GetStatus();
                await Application.Current.Dispatcher.InvokeAsync(() =>
                {
                    RuntimeOutputStatus.Clear();
                    foreach (var output in status.Outputs)
                    {
                        RuntimeOutputStatus.Add(
                            $"{output.FriendlyName}: {output.BufferedFrames}/{output.TargetBufferedFrames} frames, ratio {output.ResampleRatio:F6}, underruns {output.Underruns}");
                    }
                });

                await Task.Delay(1000, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Expected when stopping the engine or closing the app.
        }
    }

    private static async Task ShowErrorAsync(string title, Exception exception)
    {
        await Application.Current.Dispatcher.InvokeAsync(() =>
        {
            MessageBox.Show(
                Application.Current.MainWindow,
                exception.Message,
                title,
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        });
    }
}
