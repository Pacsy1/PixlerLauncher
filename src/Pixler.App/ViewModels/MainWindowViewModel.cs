using CommunityToolkit.Mvvm.ComponentModel;
using Pixler.Core.Services;

namespace Pixler.App.ViewModels;

public partial class MainWindowViewModel : ViewModelBase
{
    public MainWindowViewModel(IAppPaths appPaths)
    {
        DataRoot = appPaths.DataRoot;
        IsPortable = appPaths.IsPortable;
        StatusText = "Ready. Milestone 1 foundation is in place.";
    }

    public static string Title => "Pixler Launcher";

    [ObservableProperty]
    public partial string StatusText { get; set; }

    [ObservableProperty]
    public partial string DataRoot { get; set; }

    [ObservableProperty]
    public partial bool IsPortable { get; set; }
}
