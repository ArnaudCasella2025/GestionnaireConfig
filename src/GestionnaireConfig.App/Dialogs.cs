using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace GestionnaireConfig.App;

public static class Dialogs
{
    private static Window? Owner => Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive)
                                    ?? Application.Current?.MainWindow;

    public static string? PickFile(string? current, string filter = "Tous les fichiers (*.*)|*.*", string title = "Choisir un fichier")
    {
        var dlg = new OpenFileDialog { Filter = filter, Title = title, CheckFileExists = true };
        var dir = SafeDir(current, isFile: true);
        if (dir is not null) dlg.InitialDirectory = dir;
        return dlg.ShowDialog(Owner) == true ? dlg.FileName : null;
    }

    public static string? PickFolder(string? current, string title = "Choisir un dossier")
    {
        var dlg = new OpenFolderDialog { Title = title };
        var dir = SafeDir(current, isFile: false);
        if (dir is not null) dlg.InitialDirectory = dir;
        return dlg.ShowDialog(Owner) == true ? dlg.FolderName : null;
    }

    public static string? SaveFile(string defaultName, string filter)
    {
        var dlg = new SaveFileDialog { FileName = defaultName, Filter = filter };
        return dlg.ShowDialog(Owner) == true ? dlg.FileName : null;
    }

    private static string? SafeDir(string? path, bool isFile)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            var d = isFile && !Directory.Exists(path) ? Path.GetDirectoryName(path) : path;
            return d is not null && Directory.Exists(d) ? d : null;
        }
        catch { return null; }
    }

    private static MessageBoxResult Show(string message, string title, MessageBoxButton buttons, MessageBoxImage icon, MessageBoxResult def)
    {
        var owner = Owner;
        return owner is null
            ? MessageBox.Show(message, title, buttons, icon, def)
            : MessageBox.Show(owner, message, title, buttons, icon, def);
    }

    public static void Error(string message, string title = "Erreur") =>
        Show(message, title, MessageBoxButton.OK, MessageBoxImage.Error, MessageBoxResult.OK);

    public static void Info(string message, string title = "Gestionnaire de configuration") =>
        Show(message, title, MessageBoxButton.OK, MessageBoxImage.Information, MessageBoxResult.OK);

    public static bool Confirm(string message, string title = "Confirmation", MessageBoxImage icon = MessageBoxImage.Question) =>
        Show(message, title, MessageBoxButton.YesNo, icon, MessageBoxResult.No) == MessageBoxResult.Yes;

    public static MessageBoxResult YesNoCancel(string message, string title = "Confirmation") =>
        Show(message, title, MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);
}
