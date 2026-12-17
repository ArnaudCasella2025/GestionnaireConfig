using System.Windows;
using System.Windows.Threading;
using GestionnaireConfig.App.Views;

namespace GestionnaireConfig.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // --smoke <dossier> : ouvre toutes les fenêtres avec des données d'exemple (contrôle automatique en CI)
        if (e.Args.Length >= 1 && e.Args[0] == "--smoke")
        {
            Shutdown(SmokeTest.Run(e.Args.Length >= 2 ? e.Args[1] : "smoke"));
            return;
        }
        // --captures <dossier> : captures d'écran du tutoriel (données de démonstration)
        if (e.Args.Length >= 1 && e.Args[0] == "--captures")
        {
            Shutdown(TutorialCaptures.Run(e.Args.Length >= 2 ? e.Args[1] : "captures"));
            return;
        }
        var main = new MainWindow();
        MainWindow = main;
        main.Show();
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        if (SmokeTest.IsRunning) return;   // laissé à SmokeTest
        if (TutorialCaptures.IsRunning) { TutorialCaptures.Errors.Add(e.Exception.ToString()); e.Handled = true; return; }
        MessageBox.Show(e.Exception.Message, "Erreur inattendue", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
