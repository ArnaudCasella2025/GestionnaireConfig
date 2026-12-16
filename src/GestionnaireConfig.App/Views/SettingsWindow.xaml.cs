using System.Windows;

namespace GestionnaireConfig.App.Views;

public partial class SettingsWindow : Window
{
    public SettingsWindow()
    {
        InitializeComponent();
        WindowFit.Attach(this);
    }

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;
}
