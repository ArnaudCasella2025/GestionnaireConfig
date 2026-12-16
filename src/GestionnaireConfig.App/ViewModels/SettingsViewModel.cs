using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GestionnaireConfig.Core.Models;
using GestionnaireConfig.Core.Services;

namespace GestionnaireConfig.App.ViewModels;

/// <summary>Édite une copie des paramètres ; appliquée seulement si l'utilisateur valide.</summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly SettingsStore _store;

    public SettingsViewModel(AppSettings settings, SettingsStore store)
    {
        _settings = settings;
        _store = store;
    }

    [ObservableProperty] private AppSettings _settings;

    public string DefaultProfilesFolder => System.IO.Path.Combine(_store.AppDataFolder, "Profiles");
    public string SettingsFilePath => _store.SettingsPath;
    public string VersionLabel => AppInfo.Label;
    public ComponentKind[] Components { get; } = Enum.GetValues<ComponentKind>();
    public VersionOperator[] SourceOperators { get; } = Enum.GetValues<VersionOperator>();
    public VersionOperator[] TargetOperators { get; } = Enum.GetValues<VersionOperator>().Where(o => o != VersionOperator.Any).ToArray();

    [ObservableProperty] private ExperienceDefinition? _selectedExperience;
    [ObservableProperty] private BuildVersion? _selectedBuild;
    [ObservableProperty] private CompatibilityRule? _selectedRule;

    [RelayCommand]
    private void AddExperience()
    {
        var e = new ExperienceDefinition { Name = "Nouvelle expérience" };
        Settings.Experiences.Add(e);
        SelectedExperience = e;
    }

    [RelayCommand]
    private void RemoveExperience()
    {
        if (SelectedExperience is null) return;
        var used = Settings.Builds.Count(b => b.Experience == SelectedExperience.Name);
        if (used > 0 && !Dialogs.Confirm($"{used} build(s) référencent « {SelectedExperience.Name} ». Supprimer quand même l'expérience ?"))
            return;
        Settings.Experiences.Remove(SelectedExperience);
    }

    [RelayCommand]
    private void AddBuild()
    {
        var prev = SelectedBuild ?? Settings.Builds.LastOrDefault();
        var b = new BuildVersion { Experience = prev?.Experience ?? Settings.Experiences.FirstOrDefault()?.Name ?? "" };
        Settings.Builds.Add(b);
        SelectedBuild = b;
    }

    [RelayCommand]
    private void RemoveBuild()
    {
        if (SelectedBuild is not null) Settings.Builds.Remove(SelectedBuild);
    }

    [RelayCommand]
    private void ReadPackage()
    {
        if (SelectedBuild is null) { Dialogs.Info("Sélectionnez un build."); return; }
        try { Dialogs.Info($"Package : {ApkReader.ReadPackageName(SelectedBuild.ApkPath)}", "Lecture de l'APK"); }
        catch (Exception ex) { Dialogs.Error(ex.Message, "Lecture de l'APK"); }
    }

    [RelayCommand]
    private void AddRule()
    {
        var r = new CompatibilityRule();
        Settings.CompatibilityRules.Add(r);
        SelectedRule = r;
    }

    [RelayCommand]
    private void RemoveRule()
    {
        if (SelectedRule is not null) Settings.CompatibilityRules.Remove(SelectedRule);
    }

    [RelayCommand]
    private async Task TestAdb()
    {
        try
        {
            var adb = new AdbClient(Settings.AdbPath, Settings.AdbInstallOptions);
            var devices = await Task.Run(() => adb.GetDevicesAsync());
            Dialogs.Info($"ADB fonctionne. {devices.Count} casque(s) détecté(s).", "Test ADB");
        }
        catch (Exception ex) { Dialogs.Error(ex.Message, "Test ADB"); }
    }

    [RelayCommand]
    private void Export()
    {
        var f = Dialogs.SaveFile("parametres-gestionnaire.json", "Paramètres (*.json)|*.json");
        if (f is null) return;
        try { Json.Save(f, Settings); }
        catch (Exception ex) { Dialogs.Error(ex.Message); }
    }

    [RelayCommand]
    private void Import()
    {
        var f = Dialogs.PickFile(null, "Paramètres (*.json)|*.json", "Importer des paramètres");
        if (f is null) return;
        if (!Dialogs.Confirm("Remplacer tous les paramètres actuels par ceux du fichier ?\n(Rien n'est enregistré tant que vous ne cliquez pas sur OK.)"))
            return;
        try { Settings = Json.Load<AppSettings>(f); }
        catch (Exception ex) { Dialogs.Error($"Fichier invalide : {ex.Message}"); }
    }
}
