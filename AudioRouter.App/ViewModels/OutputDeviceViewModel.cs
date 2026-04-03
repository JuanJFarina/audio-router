using System.Collections.ObjectModel;
using AudioRouter.Core.Engine;
using AudioRouter.Core.Models;
using AudioRouter.Core.Routing;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AudioRouter.App.ViewModels;

public sealed class OutputDeviceViewModel : ObservableObject
{
    private readonly int _slotNumber;
    private AudioDeviceInfo? _selectedDevice;
    private bool _isEnabled = true;
    private double _delayMilliseconds;
    private SpeakerRole _selectedRole = SpeakerRole.Front;
    private double _gainDb;
    private double _driftTrimPpm;
    private int _sourceChannelCount = AudioFormat.DefaultInputChannels;
    private OutputRuntimeState _runtimeState = OutputRuntimeState.Stopped;
    private string _runtimeMessage = "Not running";

    public OutputDeviceViewModel(int slotNumber)
    {
        _slotNumber = slotNumber;
        InitializeMixRows();

        foreach (var band in OutputDeviceConfiguration.CreateDefaultEqBands())
        {
            var bandViewModel = new EqBandViewModel();
            bandViewModel.ApplyConfiguration(band);
            EqualizerBands.Add(bandViewModel);
        }
    }

    public IReadOnlyList<SpeakerRole> AvailableRoles { get; } =
        Enum.GetValues<SpeakerRole>();

    public ObservableCollection<MixRowViewModel> MixRows { get; } = [];

    public ObservableCollection<EqBandViewModel> EqualizerBands { get; } = [];

    public string DisplayName => SelectedDevice?.FriendlyName ?? $"Output {_slotNumber}";

    public AudioDeviceInfo? SelectedDevice
    {
        get => _selectedDevice;
        set
        {
            if (SetProperty(ref _selectedDevice, value))
            {
                OnPropertyChanged(nameof(DisplayName));
            }
        }
    }

    public bool IsEnabled
    {
        get => _isEnabled;
        set => SetProperty(ref _isEnabled, value);
    }

    public double DelayMilliseconds
    {
        get => _delayMilliseconds;
        set => SetProperty(ref _delayMilliseconds, Math.Clamp(value, 0, 500));
    }

    public SpeakerRole SelectedRole
    {
        get => _selectedRole;
        set => SetProperty(ref _selectedRole, value);
    }

    public double GainDb
    {
        get => _gainDb;
        set => SetProperty(ref _gainDb, Math.Clamp(value, -24, 24));
    }

    public double DriftTrimPpm
    {
        get => _driftTrimPpm;
        set => SetProperty(ref _driftTrimPpm, Math.Clamp(value, -1000, 1000));
    }

    public OutputRuntimeState RuntimeState
    {
        get => _runtimeState;
        private set
        {
            if (SetProperty(ref _runtimeState, value))
            {
                OnPropertyChanged(nameof(IsRuntimeActive));
            }
        }
    }

    public string RuntimeMessage
    {
        get => _runtimeMessage;
        private set => SetProperty(ref _runtimeMessage, value);
    }

    public bool IsRuntimeActive => RuntimeState == OutputRuntimeState.Running;

    public void SetSourceChannelCount(int sourceChannelCount)
    {
        if (_sourceChannelCount == sourceChannelCount && MixRows.Count == sourceChannelCount)
        {
            return;
        }

        _sourceChannelCount = Math.Max(1, sourceChannelCount);
        InitializeMixRows();
    }

    public void ApplyRecommendedPreset(SurroundConfiguration surroundConfiguration)
    {
        var matrix = ChannelMapper.CreatePreset(_sourceChannelCount, AudioFormat.DefaultOutputChannels, SelectedRole, surroundConfiguration);
        ApplyMatrix(matrix.ToArray());
    }

    public void ApplyConfiguration(OutputDeviceConfiguration configuration, IReadOnlyList<AudioDeviceInfo> availableDevices, int sourceChannelCount)
    {
        SetSourceChannelCount(sourceChannelCount);
        SelectedDevice = availableDevices.FirstOrDefault(device => string.Equals(device.Id, configuration.DeviceId, StringComparison.OrdinalIgnoreCase));
        IsEnabled = configuration.IsEnabled;
        DelayMilliseconds = configuration.DelayMilliseconds;
        SelectedRole = configuration.Role;
        GainDb = configuration.GainDb;
        DriftTrimPpm = configuration.DriftTrimPpm;
        ApplyMatrix(configuration.MatrixGains);

        EqualizerBands.Clear();
        foreach (var band in configuration.EqualizerBands)
        {
            var bandViewModel = new EqBandViewModel();
            bandViewModel.ApplyConfiguration(band);
            EqualizerBands.Add(bandViewModel);
        }
    }

    public OutputDeviceConfiguration ToConfiguration() =>
        new()
        {
            DeviceId = SelectedDevice?.Id ?? string.Empty,
            FriendlyName = SelectedDevice?.FriendlyName ?? DisplayName,
            IsEnabled = IsEnabled,
            OutputChannelCount = AudioFormat.DefaultOutputChannels,
            DelayMilliseconds = DelayMilliseconds,
            Role = SelectedRole,
            GainDb = GainDb,
            DriftTrimPpm = DriftTrimPpm,
            MatrixGains = CaptureMatrix(),
            EqualizerBands = EqualizerBands.Select(band => band.ToConfiguration()).ToList(),
        };

    public void SetRuntimeStatus(EngineOutputStatus status)
    {
        RuntimeState = status.RuntimeState;

        RuntimeMessage = status.RuntimeState switch
        {
            OutputRuntimeState.Running =>
                $"Running, {status.BufferedMilliseconds:F0} ms buffered, underruns {status.Underruns}",
            OutputRuntimeState.WaitingForSource =>
                "Waiting for source audio",
            OutputRuntimeState.Starting =>
                "Starting output stream...",
            OutputRuntimeState.Failed =>
                string.IsNullOrWhiteSpace(status.ErrorMessage) ? "Output failed" : status.ErrorMessage,
            OutputRuntimeState.Stopping =>
                "Stopping output stream...",
            OutputRuntimeState.Requested =>
                "Requested for next routing session",
            _ =>
                "Stopped",
        };
    }

    public void ClearRuntimeStatus(string message = "Not running")
    {
        RuntimeState = OutputRuntimeState.Stopped;
        RuntimeMessage = message;
    }

    private float[] CaptureMatrix()
    {
        var gains = new float[MixRows.Count * AudioFormat.DefaultOutputChannels];
        var offset = 0;

        foreach (var row in MixRows)
        {
            foreach (var cell in row.Cells)
            {
                gains[offset++] = (float)cell.Gain;
            }
        }

        return gains;
    }

    private void ApplyMatrix(float[] matrixGains)
    {
        if (matrixGains.Length != MixRows.Count * AudioFormat.DefaultOutputChannels)
        {
            return;
        }

        var offset = 0;
        foreach (var row in MixRows)
        {
            foreach (var cell in row.Cells)
            {
                cell.Gain = matrixGains[offset++];
            }
        }
    }

    private void InitializeMixRows()
    {
        var existingGains = CaptureExistingGains();
        MixRows.Clear();

        var sourceLabels = AudioFormat.GetChannelLabels(_sourceChannelCount);
        var outputLabels = AudioFormat.GetChannelLabels(AudioFormat.DefaultOutputChannels);

        for (var sourceIndex = 0; sourceIndex < _sourceChannelCount; sourceIndex++)
        {
            var cells = new List<MixCellViewModel>();

            for (var outputIndex = 0; outputIndex < AudioFormat.DefaultOutputChannels; outputIndex++)
            {
                var existingGain = existingGains.TryGetValue((sourceIndex, outputIndex), out var gain)
                    ? gain
                    : GetDefaultGain(sourceIndex, outputIndex);

                cells.Add(new MixCellViewModel(outputLabels[outputIndex], existingGain));
            }

            MixRows.Add(new MixRowViewModel(sourceLabels[sourceIndex], cells));
        }
    }

    private Dictionary<(int Source, int Output), double> CaptureExistingGains()
    {
        var gains = new Dictionary<(int Source, int Output), double>();

        for (var sourceIndex = 0; sourceIndex < MixRows.Count; sourceIndex++)
        {
            var row = MixRows[sourceIndex];
            for (var outputIndex = 0; outputIndex < row.Cells.Count; outputIndex++)
            {
                gains[(sourceIndex, outputIndex)] = row.Cells[outputIndex].Gain;
            }
        }

        return gains;
    }

    private static double GetDefaultGain(int sourceIndex, int outputIndex) =>
        sourceIndex == outputIndex ? 1.0 : 0.0;
}
