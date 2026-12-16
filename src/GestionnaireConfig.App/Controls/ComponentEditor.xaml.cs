using System.Windows;
using System.Windows.Controls;
using GestionnaireConfig.Core.Models;

namespace GestionnaireConfig.App.Controls;

/// <summary>Éditeur d'une application PC : dossier cible + tableau des versions.</summary>
public partial class ComponentEditor : UserControl
{
    public static readonly DependencyProperty HintProperty =
        DependencyProperty.Register(nameof(Hint), typeof(string), typeof(ComponentEditor), new PropertyMetadata(""));

    public ComponentEditor() => InitializeComponent();

    public string Hint { get => (string)GetValue(HintProperty); set => SetValue(HintProperty, value); }

    private ComponentSettings? Settings => DataContext as ComponentSettings;

    private void OnAdd(object sender, RoutedEventArgs e)
    {
        if (Settings is null) return;
        var last = Settings.Versions.LastOrDefault();
        var v = new AppVersion { ExeName = last?.ExeName ?? "" };
        Settings.Versions.Add(v);
        VersionsGrid.SelectedItem = v;
        VersionsGrid.ScrollIntoView(v);
    }

    private void OnRemove(object sender, RoutedEventArgs e)
    {
        if (Settings is not null && VersionsGrid.SelectedItem is AppVersion v) Settings.Versions.Remove(v);
    }
}
