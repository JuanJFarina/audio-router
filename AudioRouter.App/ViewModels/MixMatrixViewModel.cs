using System.Collections.ObjectModel;

namespace AudioRouter.App.ViewModels;

public sealed class MixMatrixViewModel
{
    public MixMatrixViewModel(ObservableCollection<OutputDeviceViewModel> outputs)
    {
        Outputs = outputs;
    }

    public ObservableCollection<OutputDeviceViewModel> Outputs { get; }
}
