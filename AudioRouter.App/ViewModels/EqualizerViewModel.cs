using System.Collections.ObjectModel;

namespace AudioRouter.App.ViewModels;

public sealed class EqualizerViewModel
{
    public EqualizerViewModel(ObservableCollection<OutputDeviceViewModel> outputs)
    {
        Outputs = outputs;
    }

    public ObservableCollection<OutputDeviceViewModel> Outputs { get; }
}
