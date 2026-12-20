using FikaFinans.Wpf.ViewModels;
using MahApps.Metro.Controls;

namespace FikaFinans.Wpf.Views;

public partial class SettingsWindow : MetroWindow
{
    public SettingsWindow(SettingsViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;

        // The view model follows the app-wide sign-in state; let go of it with the window.
        Closed += (_, _) => viewModel.Dispose();
    }
}
