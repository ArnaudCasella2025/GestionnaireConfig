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
        HookBuilds(settings);
    }

    [ObservableProperty] private AppSettings _settings;

    partial void OnSettingsChanged(AppSettings value) => HookBuilds(value);

    // ---- Remplissage automatique du package quand l'APK d'une ligne devient lisible ----
    private void HookBuilds(AppSettings settings)
    {
        foreach (var list in new[] { settings.Builds, settings.Daemons })
        {
            foreach (var b in list) b.PropertyChanged += OnBuildChanged;
            list.CollectionChanged += (_, e) =>
            {
                foreach (var b in e.NewItems?.OfType<BuildVersion>() ?? []) b.PropertyChanged += OnBuildChanged;
                foreach (var b in e.OldItems?.OfType<BuildVersion>() ?? []) b.PropertyChanged -= OnBuildChanged;
            };
        }
    }

    private void OnBuildChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (sender is BuildVersion b && e.PropertyName is nameof(BuildVersion.DriveFolder) or nameof(BuildVersion.ApkName))
            TryFillPackage(b);
    }

    /// <summary>Lit le package si l'APK existe ; retourne l'erreur sinon (sans rien modifier).</summary>
    private static string? TryFillPackage(BuildVersion b)
    {
        if (string.IsNullOrWhiteSpace(b.DriveFolder) || string.IsNullOrWhiteSpace(b.ApkName))
            return "Renseignez l'emplacement et le nom de l'APK.";
        try
        {
            if (!System.IO.File.Exists(b.ApkPath)) return $"APK introuvable : {b.ApkPath}";
            b.PackageOverride = ApkReader.ReadPackageName(b.ApkPath);
            return null;
        }
        catch (Exception ex) { return ex.Message; }
    }

    public string DefaultProfilesFolder => System.IO.Path.Combine(_store.AppDataFolder, "Profiles");
    public string SettingsFilePath => _store.SettingsPath;
    public string VersionLabel => AppInfo.Label;
    public ComponentKind[] Components { get; } = Enum.GetValues<ComponentKind>();
    public VersionOperator[] SourceOperators { get; } = Enum.GetValues<VersionOperator>();
    public VersionOperator[] TargetOperators { get; } = Enum.GetValues<VersionOperator>().Where(o => o != VersionOperator.Any).ToArray();

    [ObservableProperty] private ExperienceDefinition? _selectedExperience;
    [ObservableProperty] private BuildVersion? _selectedBuild;
    [ObservableProperty] private CompatibilityRule? _selectedRule;
    [ObservableProperty] private BuildVersion? _selectedDaemon;
    [ObservableProperty] private DaemonCommand? _selectedDaemonCommand;

    [RelayCommand]
    private void AddDaemonVersion()
    {
        var d = new BuildVersion();
        Settings.Daemons.Add(d);
        SelectedDaemon = d;
    }

    [RelayCommand]
    private void RemoveDaemonVersion()
    {
        if (SelectedDaemon is not null) Settings.Daemons.Remove(SelectedDaemon);
    }

    [RelayCommand]
    private void AddDaemonRight()
    {
        var c = new DaemonCommand();
        Settings.DaemonCommands.Add(c);
        SelectedDaemonCommand = c;
    }

    [RelayCommand]
    private void RemoveDaemonRight()
    {
        if (SelectedDaemonCommand is not null) Settings.DaemonCommands.Remove(SelectedDaemonCommand);
    }

    [RelayCommand]
    private void ResetDaemonRights()
    {
        if (!Dialogs.Confirm("Remplacer la liste des commandes par celle d'origine (device owner, appops, accessibilité) ?")) return;
        Settings.DaemonCommands.Clear();
        foreach (var c in DaemonCommand.Defaults()) Settings.DaemonCommands.Add(c);
    }

    private static string Describe(BuildVersion b) =>
        string.IsNullOrWhiteSpace(b.Experience) ? $"Version {b.Version}" : $"Build {b.Experience} {b.Version}";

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

    /// <summary>Bouton « Lire » d'une ligne : remplit le champ Package depuis l'APK de cette ligne.</summary>
    [RelayCommand]
    private void ReadPackage(BuildVersion? build)
    {
        if (build is null) return;
        Select(build);
        var error = TryFillPackage(build);
        if (error is not null)
            Dialogs.Error($"{Describe(build)} : {error}", "Lecture du package");
    }

    /// <summary>Bouton « … » d'une ligne : choix du fichier .apk (emplacement + nom + package).</summary>
    [RelayCommand]
    private void PickApk(BuildVersion? build)
    {
        if (build is null) return;
        Select(build);
        var file = Dialogs.PickFile(string.IsNullOrWhiteSpace(build.ApkName) ? build.DriveFolder : build.ApkPath,
            "APK Android (*.apk)|*.apk", "Choisir l'APK");
        if (file is null) return;
        build.DriveFolder = System.IO.Path.GetDirectoryName(file) ?? "";
        build.ApkName = System.IO.Path.GetFileName(file);   // déclenche la lecture du package
        var error = TryFillPackage(build);
        if (error is not null) Dialogs.Error($"APK sélectionné, mais package illisible : {error}\nVous pouvez saisir le package à la main.", "Lecture du package");
    }

    private void Select(BuildVersion b)
    {
        if (Settings.Daemons.Contains(b)) SelectedDaemon = b; else SelectedBuild = b;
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
