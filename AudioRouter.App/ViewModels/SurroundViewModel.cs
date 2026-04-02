using System.Collections.ObjectModel;
using AudioRouter.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AudioRouter.App.ViewModels;

public sealed class SurroundViewModel : ObservableObject
{
    private SurroundMode _selectedMode = SurroundMode.Stereo;
    private double _rearDelayMilliseconds = 20;
    private double _rearAmbienceGainDb = -6;
    private double _centerMixGainDb = -3;
    private double _lfeGainDb = -12;

    public SurroundViewModel(ObservableCollection<OutputDeviceViewModel> outputs)
    {
        Outputs = outputs;
    }

    public ObservableCollection<OutputDeviceViewModel> Outputs { get; }

    public IReadOnlyList<SurroundMode> AvailableModes { get; } =
        Enum.GetValues<SurroundMode>();

    public SurroundMode SelectedMode
    {
        get => _selectedMode;
        set => SetProperty(ref _selectedMode, value);
    }

    public double RearDelayMilliseconds
    {
        get => _rearDelayMilliseconds;
        set => SetProperty(ref _rearDelayMilliseconds, Math.Clamp(value, 0, 60));
    }

    public double RearAmbienceGainDb
    {
        get => _rearAmbienceGainDb;
        set => SetProperty(ref _rearAmbienceGainDb, Math.Clamp(value, -24, 12));
    }

    public double CenterMixGainDb
    {
        get => _centerMixGainDb;
        set => SetProperty(ref _centerMixGainDb, Math.Clamp(value, -24, 12));
    }

    public double LfeGainDb
    {
        get => _lfeGainDb;
        set => SetProperty(ref _lfeGainDb, Math.Clamp(value, -24, 12));
    }

    public SurroundConfiguration BuildConfiguration() =>
        new()
        {
            Mode = SelectedMode,
            RearDelayMilliseconds = RearDelayMilliseconds,
            RearAmbienceGainDb = RearAmbienceGainDb,
            CenterMixGainDb = CenterMixGainDb,
            LfeGainDb = LfeGainDb,
        };

    public void ApplyConfiguration(SurroundConfiguration configuration)
    {
        SelectedMode = configuration.Mode;
        RearDelayMilliseconds = configuration.RearDelayMilliseconds;
        RearAmbienceGainDb = configuration.RearAmbienceGainDb;
        CenterMixGainDb = configuration.CenterMixGainDb;
        LfeGainDb = configuration.LfeGainDb;
    }
}
