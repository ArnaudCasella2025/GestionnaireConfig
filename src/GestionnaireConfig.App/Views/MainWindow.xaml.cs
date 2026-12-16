using System.ComponentModel;
using System.Windows;
using GestionnaireConfig.App.ViewModels;

namespace GestionnaireConfig.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        WindowFit.Attach(this);
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        if (vm.IsBusy && !Dialogs.Confirm("Un déploiement est en cours. Quitter quand même ?", icon: MessageBoxImage.Warning))
        {
            e.Cancel = true;
            return;
        }
        if (!vm.ConfirmDiscardChanges()) e.Cancel = true;
    }
}
