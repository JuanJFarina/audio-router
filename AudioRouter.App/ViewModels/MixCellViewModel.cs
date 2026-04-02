using CommunityToolkit.Mvvm.ComponentModel;

namespace AudioRouter.App.ViewModels;

public sealed class MixCellViewModel : ObservableObject
{
    private double _gain;

    public MixCellViewModel(string outputChannelName, double gain = 0)
    {
        OutputChannelName = outputChannelName;
        _gain = gain;
    }

    public string OutputChannelName { get; }

    public double Gain
    {
        get => _gain;
        set => SetProperty(ref _gain, Math.Clamp(value, -2.0, 2.0));
    }
}
