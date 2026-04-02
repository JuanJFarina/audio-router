using AudioRouter.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AudioRouter.App.ViewModels;

public sealed class EqBandViewModel : ObservableObject
{
    private bool _isEnabled = true;
    private FilterType _selectedType = FilterType.Peak;
    private double _frequency = 1000;
    private double _gainDb;
    private double _q = 0.707;

    public IReadOnlyList<FilterType> AvailableFilterTypes { get; } =
        Enum.GetValues<FilterType>();

    public bool IsEnabled
    {
        get => _isEnabled;
        set => SetProperty(ref _isEnabled, value);
    }

    public FilterType SelectedType
    {
        get => _selectedType;
        set => SetProperty(ref _selectedType, value);
    }

    public double Frequency
    {
        get => _frequency;
        set => SetProperty(ref _frequency, Math.Clamp(value, 20, 20_000));
    }

    public double GainDb
    {
        get => _gainDb;
        set => SetProperty(ref _gainDb, Math.Clamp(value, -24, 24));
    }

    public double Q
    {
        get => _q;
        set => SetProperty(ref _q, Math.Clamp(value, 0.1, 20));
    }

    public EqBandConfiguration ToConfiguration() =>
        new()
        {
            IsEnabled = IsEnabled,
            Type = SelectedType,
            Frequency = Frequency,
            GainDb = GainDb,
            Q = Q,
        };

    public void ApplyConfiguration(EqBandConfiguration configuration)
    {
        IsEnabled = configuration.IsEnabled;
        SelectedType = configuration.Type;
        Frequency = configuration.Frequency;
        GainDb = configuration.GainDb;
        Q = configuration.Q;
    }
}
