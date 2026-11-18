using System.Windows;
using WfpManager.App.ViewModels;

namespace WfpManager.App;

public partial class MainWindow : Window
{
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
