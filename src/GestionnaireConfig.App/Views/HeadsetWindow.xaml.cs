using System.Windows;
using GestionnaireConfig.App.ViewModels;

namespace GestionnaireConfig.App.Views;

public partial class HeadsetWindow : Window
{
    public HeadsetWindow() => InitializeComponent();

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is not HeadsetViewModel vm) return;
        vm.RequestClose += Close;
        await vm.Refresh();
    }
}
