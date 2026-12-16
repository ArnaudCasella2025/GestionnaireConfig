using System.Windows;

namespace GestionnaireConfig.App.Views;

public partial class SettingsWindow : Window
{
    public SettingsWindow() => InitializeComponent();

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;
}
