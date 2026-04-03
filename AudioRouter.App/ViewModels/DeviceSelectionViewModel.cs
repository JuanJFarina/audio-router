using System.Collections.ObjectModel;
using AudioRouter.Core.Engine;
using AudioRouter.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AudioRouter.App.ViewModels;

public sealed class DeviceSelectionViewModel : ObservableObject
{
    private AudioIngressMode _selectedIngressMode = AudioIngressMode.VirtualPlayback;
    private AudioDeviceInfo? _selectedInputDevice;
    private int _sourceChannelCount = AudioFormat.DefaultInputChannels;

    public DeviceSelectionViewModel()
    {
        AddOutputCommand = new RelayCommand(AddOutput);
        RemoveOutputCommand = new RelayCommand<OutputDeviceViewModel?>(RemoveOutput);
        AddOutput();
    }

    public ObservableCollection<AudioDeviceInfo> CaptureDevices { get; } = [];

    public ObservableCollection<AudioDeviceInfo> RenderDevices { get; } = [];

    public ObservableCollection<AudioDeviceInfo> SelectableInputDevices { get; } = [];

    public ObservableCollection<OutputDeviceViewModel> Outputs { get; } = [];

    public ObservableCollection<string> CapabilityWarnings { get; } = [];

    public IRelayCommand AddOutputCommand { get; }

    public IRelayCommand<OutputDeviceViewModel?> RemoveOutputCommand { get; }

    public IReadOnlyList<AudioIngressMode> AvailableIngressModes { get; } =
        Enum.GetValues<AudioIngressMode>();

    public AudioIngressMode SelectedIngressMode
    {
        get => _selectedIngressMode;
        set
        {
            if (SetProperty(ref _selectedIngressMode, value))
            {
                RefreshSelectableInputs();
            }
        }
    }

    public AudioDeviceInfo? SelectedInputDevice
    {
        get => _selectedInputDevice;
        set
        {
            if (SetProperty(ref _selectedInputDevice, value) && value is not null)
            {
                SourceChannelCount = Math.Max(1, value.ChannelCount);
            }
        }
    }

    public int SourceChannelCount
    {
        get => _sourceChannelCount;
        set
        {
            var normalized = Math.Clamp(value, 1, 8);
            if (SetProperty(ref _sourceChannelCount, normalized))
            {
                foreach (var output in Outputs)
                {
                    output.SetSourceChannelCount(normalized);
                }
            }
        }
    }

    public void UpdateAvailableDevices(IReadOnlyList<AudioDeviceInfo> captureDevices, IReadOnlyList<AudioDeviceInfo> renderDevices)
    {
        ReplaceCollection(CaptureDevices, captureDevices);
        ReplaceCollection(RenderDevices, renderDevices);
        RefreshSelectableInputs();

        foreach (var output in Outputs)
        {
            output.SetSourceChannelCount(SourceChannelCount);
        }
    }

    public void UpdateCapabilityWarnings(IEnumerable<string> warnings)
    {
        ReplaceCollection(CapabilityWarnings, warnings.ToList());
    }

    public AudioSourceConfiguration BuildSourceConfiguration() =>
        new()
        {
            Mode = SelectedIngressMode,
            DeviceId = SelectedInputDevice?.Id ?? string.Empty,
            ChannelCount = SourceChannelCount,
        };

    public void ApplyConfiguration(RouterConfiguration configuration)
    {
        SelectedIngressMode = configuration.Source.Mode;
        SourceChannelCount = Math.Max(1, configuration.Source.ChannelCount);
        SelectedInputDevice = SelectableInputDevices.FirstOrDefault(device =>
            string.Equals(device.Id, configuration.Source.DeviceId, StringComparison.OrdinalIgnoreCase))
            ?? SelectableInputDevices.FirstOrDefault(device => device.IsDefault)
            ?? SelectableInputDevices.FirstOrDefault();

        Outputs.Clear();

        if (configuration.Outputs.Count == 0)
        {
            AddOutput();
            return;
        }

        for (var index = 0; index < configuration.Outputs.Count; index++)
        {
            var outputViewModel = new OutputDeviceViewModel(index + 1);
            outputViewModel.ApplyConfiguration(configuration.Outputs[index], RenderDevices, SourceChannelCount);
            Outputs.Add(outputViewModel);
        }
    }

    private void AddOutput()
    {
        var outputViewModel = new OutputDeviceViewModel(Outputs.Count + 1);
        outputViewModel.SetSourceChannelCount(SourceChannelCount);
        outputViewModel.IsEnabled = Outputs.Count == 0;
        Outputs.Add(outputViewModel);
    }

    private void RemoveOutput(OutputDeviceViewModel? output)
    {
        if (output is null)
        {
            return;
        }

        Outputs.Remove(output);

        if (Outputs.Count == 0)
        {
            AddOutput();
        }
    }

    private void RefreshSelectableInputs()
    {
        var devices = SelectedIngressMode == AudioIngressMode.VirtualPlayback ? CaptureDevices : RenderDevices;
        ReplaceCollection(SelectableInputDevices, devices);

        if (SelectedInputDevice is null || !SelectableInputDevices.Any(device => device.Id == SelectedInputDevice.Id))
        {
            SelectedInputDevice = SelectableInputDevices.FirstOrDefault(device => device.IsDefault)
                ?? SelectableInputDevices.FirstOrDefault();
        }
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
