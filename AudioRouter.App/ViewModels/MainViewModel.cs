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
    private RouterLifecycleState _routerState = RouterLifecycleState.Stopped;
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
        StopCommand = new AsyncRelayCommand(StopAsync, CanStop);
        ApplyChangesCommand = new AsyncRelayCommand(ApplyChangesAsync, CanApplyChanges);
        ApplyRecommendedPresetsCommand = new RelayCommand(ApplyRecommendedPresets);
    }

    public DeviceSelectionViewModel DeviceSelection { get; }

    public MixMatrixViewModel MixMatrix { get; }

    public EqualizerViewModel Equalizer { get; }

    public SurroundViewModel Surround { get; }

    public ObservableCollection<string> RuntimeOutputStatus { get; } = [];

    public ObservableCollection<string> EventLog { get; } = [];

    public IAsyncRelayCommand RefreshDevicesCommand { get; }

    public IAsyncRelayCommand LoadConfigurationCommand { get; }

    public IAsyncRelayCommand SaveConfigurationCommand { get; }

    public IAsyncRelayCommand StartCommand { get; }

    public IAsyncRelayCommand StopCommand { get; }

    public IAsyncRelayCommand ApplyChangesCommand { get; }

    public IRelayCommand ApplyRecommendedPresetsCommand { get; }

    public string ConfigurationPath => _configurationStore.FilePath;

    public RouterLifecycleState RouterState
    {
        get => _routerState;
        private set
        {
            if (SetProperty(ref _routerState, value))
            {
                StartCommand.NotifyCanExecuteChanged();
                StopCommand.NotifyCanExecuteChanged();
                ApplyChangesCommand.NotifyCanExecuteChanged();
                OnPropertyChanged(nameof(IsRunning));
            }
        }
    }

    public bool IsRunning => RouterState == RouterLifecycleState.Running;

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public async Task InitializeAsync()
    {
        StartStatusLoop();
        await RefreshDevicesAsync();
        await LoadConfigurationAsync();
        ApplyEngineStatus(_engine.GetStatus());
    }

    public void Dispose()
    {
        StopStatusLoop();
        _engine.Dispose();
        GC.SuppressFinalize(this);
    }

    private bool CanStart() =>
        RouterState is RouterLifecycleState.Stopped or RouterLifecycleState.Faulted;

    private bool CanStop() =>
        RouterState is RouterLifecycleState.Starting or RouterLifecycleState.Running or RouterLifecycleState.Faulted;

    private bool CanApplyChanges() =>
        RouterState == RouterLifecycleState.Running;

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
            RouterState = RouterLifecycleState.Starting;
            StatusText = "Starting router...";
            var configuration = BuildConfiguration();

            await _engine.StartAsync(configuration);
            ApplyEngineStatus(_engine.GetStatus());
        }
        catch (Exception exception)
        {
            ApplyEngineStatus(_engine.GetStatus());
            await ShowErrorAsync("Unable to start the router", exception);
        }
    }

    private async Task StopAsync()
    {
        try
        {
            RouterState = RouterLifecycleState.Stopping;
            StatusText = "Stopping router...";
            await _engine.StopAsync();
            ApplyEngineStatus(_engine.GetStatus());
        }
        catch (Exception exception)
        {
            ApplyEngineStatus(_engine.GetStatus());
            await ShowErrorAsync("Unable to stop the router cleanly", exception);
        }
    }

    private async Task ApplyChangesAsync()
    {
        try
        {
            var configuration = BuildConfiguration();
            var result = await _engine.ApplyConfigurationAsync(configuration);

            switch (result.Outcome)
            {
                case ApplyConfigurationOutcome.Applied:
                    StatusText = result.Message;
                    break;

                case ApplyConfigurationOutcome.RestartRequired:
                    StatusText = result.Message;
                    await ShowInfoAsync("Restart Required", result.Message);
                    break;

                default:
                    StatusText = result.Message;
                    break;
            }

            ApplyEngineStatus(_engine.GetStatus());
        }
        catch (Exception exception)
        {
            await ShowErrorAsync("Unable to apply live changes", exception);
        }
    }

    private void ApplyRecommendedPresets()
    {
        var surroundConfiguration = Surround.BuildConfiguration();
        foreach (var output in DeviceSelection.Outputs)
        {
            output.ApplyRecommendedPreset(surroundConfiguration);
        }

        StatusText = IsRunning
            ? "Applied recommended surround/matrix presets in the editor. Click Apply Changes to push them into the running session."
            : "Applied recommended surround/matrix presets to all output routes.";
    }

    private RouterConfiguration BuildConfiguration() =>
        new()
        {
            Source = DeviceSelection.BuildSourceConfiguration(),
            Surround = Surround.BuildConfiguration(),
            Outputs = DeviceSelection.Outputs.Select(output => output.ToConfiguration()).ToList(),
            EnableAutoSync = false,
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

        var warnings = _engine.GetCapabilityWarnings(selectedOutputs).ToList();

        if (DeviceSelection.SelectedIngressMode == AudioIngressMode.Loopback &&
            DeviceSelection.SelectedInputDevice is not null &&
            selectedOutputs.Any(output => string.Equals(output.Id, DeviceSelection.SelectedInputDevice.Id, StringComparison.OrdinalIgnoreCase)))
        {
            warnings.Add("The selected loopback source cannot also be used as a routed output, or the router will re-capture its own playback path.");
        }

        DeviceSelection.UpdateCapabilityWarnings(warnings);
    }

    private void StartStatusLoop()
    {
        if (_statusLoopCancellationTokenSource is not null)
        {
            return;
        }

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
                    ApplyEngineStatus(status);
                });

                await Task.Delay(500, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Expected when stopping the engine or closing the app.
        }
    }

    private void ApplyEngineStatus(EngineStatus status)
    {
        RouterState = status.RouterState;
        StatusText = string.IsNullOrWhiteSpace(status.Message)
            ? status.RouterState.ToString()
            : $"[{status.RouterState}] {status.Message}";

        ReplaceCollection(
            RuntimeOutputStatus,
            status.Outputs.Select(output =>
            {
                var suffix = output.RuntimeState == OutputRuntimeState.Failed && !string.IsNullOrWhiteSpace(output.ErrorMessage)
                    ? $" Error: {output.ErrorMessage}"
                    : string.Empty;

                return $"{output.FriendlyName} [{output.RuntimeState}] {output.BufferedMilliseconds:F0} ms buffered, underruns {output.Underruns}, ratio {output.ResampleRatio:F6}.{suffix}";
            }).ToList());

        ReplaceCollection(EventLog, status.RecentEvents);

        var outputStatuses = status.Outputs.ToDictionary(output => output.DeviceId, StringComparer.OrdinalIgnoreCase);
        foreach (var outputViewModel in DeviceSelection.Outputs)
        {
            var deviceId = outputViewModel.SelectedDevice?.Id;

            if (string.IsNullOrWhiteSpace(deviceId))
            {
                outputViewModel.ClearRuntimeStatus("Select a device to route audio to this slot.");
                continue;
            }

            if (!outputViewModel.IsEnabled)
            {
                outputViewModel.ClearRuntimeStatus("Disabled in the current configuration.");
                continue;
            }

            if (outputStatuses.TryGetValue(deviceId, out var runtimeStatus))
            {
                outputViewModel.SetRuntimeStatus(runtimeStatus);
                continue;
            }

            outputViewModel.ClearRuntimeStatus(
                status.RouterState switch
                {
                    RouterLifecycleState.Starting => "Waiting for the router to finish starting.",
                    RouterLifecycleState.Stopping => "Stopping output stream...",
                    RouterLifecycleState.Faulted when !string.IsNullOrWhiteSpace(status.LastErrorMessage) => status.LastErrorMessage,
                    _ => "Not part of the active routing session.",
                });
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

    private static async Task ShowInfoAsync(string title, string message)
    {
        await Application.Current.Dispatcher.InvokeAsync(() =>
        {
            MessageBox.Show(
                Application.Current.MainWindow,
                message,
                title,
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        });
    }

    private static void ReplaceCollection<T>(ObservableCollection<T> collection, IReadOnlyList<T> values)
    {
        collection.Clear();
        foreach (var value in values)
        {
            collection.Add(value);
        }
    }
}
