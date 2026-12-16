using System.Windows;
using System.Windows.Controls;

namespace GestionnaireConfig.App.Controls;

/// <summary>Zone de texte de chemin + bouton "Parcourir" (fichier ou dossier).</summary>
public partial class PathBox : UserControl
{
    public static readonly DependencyProperty PathProperty = DependencyProperty.Register(
        nameof(Path), typeof(string), typeof(PathBox),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault)
        { DefaultUpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged });

    public static readonly DependencyProperty IsFolderProperty =
        DependencyProperty.Register(nameof(IsFolder), typeof(bool), typeof(PathBox), new PropertyMetadata(false));

    public static readonly DependencyProperty FilterProperty =
        DependencyProperty.Register(nameof(Filter), typeof(string), typeof(PathBox), new PropertyMetadata("Tous les fichiers (*.*)|*.*"));

    public PathBox() => InitializeComponent();

    public string Path { get => (string)GetValue(PathProperty); set => SetValue(PathProperty, value); }
    public bool IsFolder { get => (bool)GetValue(IsFolderProperty); set => SetValue(IsFolderProperty, value); }
    public string Filter { get => (string)GetValue(FilterProperty); set => SetValue(FilterProperty, value); }

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        var picked = IsFolder ? Dialogs.PickFolder(Path) : Dialogs.PickFile(Path, Filter);
        if (picked is not null) Path = picked;
    }
}
