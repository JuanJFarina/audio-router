using System.Collections.ObjectModel;

namespace AudioRouter.App.ViewModels;

public sealed class MixRowViewModel
{
    public MixRowViewModel(string sourceChannelName, IEnumerable<MixCellViewModel> cells)
    {
        SourceChannelName = sourceChannelName;
        Cells = new ObservableCollection<MixCellViewModel>(cells);
    }

    public string SourceChannelName { get; }

    public ObservableCollection<MixCellViewModel> Cells { get; }
}
