using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GestionnaireConfig.App.Views;
using GestionnaireConfig.Core.Models;
using GestionnaireConfig.Core.Services;

namespace GestionnaireConfig.App.ViewModels;

public sealed record ProfileEntry(string Path, string Name);

public sealed partial class MainViewModel : ObservableObject
{
    private readonly SettingsStore _settingsStore = new();
    private ProfileStore _profileStore;
    private CancellationTokenSource? _cts;

    public MainViewModel()
    {
        try { Settings = _settingsStore.Load(); }
        catch (Exception ex)
        {
            Dialogs.Error($"Paramètres illisibles ({_settingsStore.SettingsPath}) : {ex.Message}\nLes paramètres par défaut sont utilisés.");
            Settings = new AppSettings();
        }
        _profileStore = new ProfileStore(_settingsStore.ResolveProfilesFolder(Settings));
        ReloadProfiles();

        // Launch se regrise tout seul quand le Check a expiré
        _launchTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _launchTimer.Tick += (_, _) => RefreshLaunchState();
        _launchTimer.Start();
    }

    // ---- Check : Launch n'est disponible qu'après un Check réussi, pendant une durée limitée ----
    private readonly System.Windows.Threading.DispatcherTimer _launchTimer;
    private DateTime? _checkPassedUtc;
    private string? _checkedSnapshot;   // profil + paramètres au moment du Check

    private string Snapshot(Profile p) =>
        System.Text.Json.JsonSerializer.Serialize(p, Json.Options) + System.Text.Json.JsonSerializer.Serialize(Settings, Json.Options);

    private TimeSpan Validity => TimeSpan.FromMinutes(Math.Max(1, Settings.LaunchValidityMinutes));

    private bool CheckIsValid =>
        _checkPassedUtc is { } t && DateTime.UtcNow - t < Validity &&
        Current is not null && _checkedSnapshot == Snapshot(Current);

    /// <summary>Captures du tutoriel uniquement : état « Check réussi » sans exécuter les contrôles.</summary>
    internal void MarkCheckPassedForCaptures()
    {
        if (Current is null) return;
        _checkPassedUtc = DateTime.UtcNow;
        _checkedSnapshot = Snapshot(Current);
        RefreshLaunchState();
    }

    private void InvalidateCheck()
    {
        _checkPassedUtc = null;
        _checkedSnapshot = null;
        RefreshLaunchState();
    }

    private void RefreshLaunchState()
    {
        LaunchCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(DeployedInfo));
        OnPropertyChanged(nameof(IsCheckValid));
    }

    public bool IsCheckValid => CheckIsValid;

    /// <summary>Texte à côté des boutons : état du Check / temps restant pour Launch.</summary>
    public string LaunchInfo
    {
        get
        {
            if (_checkPassedUtc is null) return "Check nécessaire avant Launch.";
            if (Current is null || _checkedSnapshot != Snapshot(Current)) return "Profil ou paramètres modifiés depuis le Check : refaire un Check.";
            var left = Validity - (DateTime.UtcNow - _checkPassedUtc.Value);
            if (left <= TimeSpan.Zero) return "Check expiré : refaire un Check pour Launch.";
            return $"Check OK — Launch disponible encore {Math.Ceiling(left.TotalMinutes):0} min.";
        }
    }

    public AppSettings Settings { get; private set; }
    public ObservableCollection<ProfileEntry> Profiles { get; } = new();
    public ObservableCollection<DeployStep> Steps { get; } = new();
    public DeviceType[] DeviceTypes { get; } = Enum.GetValues<DeviceType>();

    /// <summary>Choix de l'étape à exécuter par Deploy (pour tester étape par étape).</summary>
    public IReadOnlyList<KeyValuePair<DeployStage, string>> DeployStages { get; } =
        Enum.GetValues<DeployStage>().Select(s => new KeyValuePair<DeployStage, string>(s, s.Label())).ToList();

    [ObservableProperty] private DeployStage _selectedDeployStage = DeployStage.All;

    // ---- Listes déroulantes (dépendent des paramètres et du profil courant) ----
    [ObservableProperty] private IReadOnlyList<string> _experienceNames = [];
    [ObservableProperty] private IReadOnlyList<string> _monitoringVersions = [];
    [ObservableProperty] private IReadOnlyList<string> _checkInVersions = [];
    [ObservableProperty] private IReadOnlyList<string> _serverVersions = [];
    [ObservableProperty] private IReadOnlyList<string> _buildVersions = [];
    [ObservableProperty] private IReadOnlyList<string> _daemonVersions = [];

    // ---- Profil courant ----
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProfile), nameof(WindowTitle))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(DuplicateCommand), nameof(DeleteCommand), nameof(ExportCommand),
        nameof(DeployCommand), nameof(LaunchCommand), nameof(RevertCommand), nameof(CheckCommand))]
    private Profile? _current;

    [ObservableProperty] private string? _currentPath;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WindowTitle))]
    [NotifyCanExecuteChangedFor(nameof(RevertCommand))]
    private bool _isDirty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    [NotifyCanExecuteChangedFor(nameof(DeployCommand), nameof(LaunchCommand), nameof(CancelCommand), nameof(NewCommand),
        nameof(DeleteCommand), nameof(OpenSettingsCommand), nameof(ImportCommand), nameof(CheckCommand))]
    private bool _isBusy;

    public bool IsIdle => !IsBusy;
    public bool HasProfile => Current is not null;
    public string VersionLabel => AppInfo.Label;
    public string WindowTitle => $"Gestionnaire de configuration {AppInfo.Label}" + (Current is null ? "" : $" — {Current.Name}{(IsDirty ? " *" : "")}");
    public string DeployedInfo => LaunchInfo;

    // ---- Sélection dans la liste ----
    private ProfileEntry? _selectedEntry;
    public ProfileEntry? SelectedEntry
    {
        get => _selectedEntry;
        set
        {
            // Pendant le rechargement de la liste, la ListBox remet sa sélection à null : ce n'est pas un choix de l'utilisateur.
            if (_reloadingProfiles) return;
            // Même entrée : rien à faire, sauf si le formulaire est vide (permet de recharger en recliquant).
            if (Equals(value, _selectedEntry) && (value is null || Current is not null)) return;
            if (!ConfirmDiscardChanges())
            {
                // rétablit visuellement l'ancienne sélection
                Application.Current.Dispatcher.BeginInvoke(() => OnPropertyChanged(nameof(SelectedEntry)));
                return;
            }
            _selectedEntry = value;
            OnPropertyChanged();
            if (value is null) { SetCurrent(null, null); return; }
            try { SetCurrent(Json.Load<Profile>(value.Path), value.Path); }
            catch (Exception ex) { Dialogs.Error($"Impossible de lire le profil : {ex.Message}"); SetCurrent(null, null); }
        }
    }

    private void SelectEntrySilently(string? path)
    {
        _selectedEntry = Profiles.FirstOrDefault(p => string.Equals(p.Path, path, StringComparison.OrdinalIgnoreCase));
        OnPropertyChanged(nameof(SelectedEntry));
    }

    private void SetCurrent(Profile? profile, string? path)
    {
        if (Current is not null) Current.PropertyChanged -= OnCurrentChanged;
        RefreshLists(profile);   // listes AVANT le profil, pour que les ComboBox trouvent leur valeur
        CurrentPath = path;
        Current = profile;
        if (profile is not null) profile.PropertyChanged += OnCurrentChanged;
        IsDirty = false;
    }

    private void OnCurrentChanged(object? sender, PropertyChangedEventArgs e)
    {
        IsDirty = true;
        if (e.PropertyName == nameof(Profile.Name)) OnPropertyChanged(nameof(WindowTitle));
        if (e.PropertyName == nameof(Profile.Experience) && Current is not null)
        {
            var keep = Current.BuildVersion;
            BuildVersions = BuildList(Current.Experience, null);
            Current.BuildVersion = BuildVersions.Contains(keep) ? keep : "";
        }
        RefreshLaunchState();
    }

    private void RefreshLists(Profile? p)
    {
        ExperienceNames = With(Settings.Experiences.Select(e => e.Name), p?.Experience);
        MonitoringVersions = With(Settings.Monitoring.Versions.Select(v => v.Version), p?.MonitoringVersion);
        CheckInVersions = With(Settings.CheckIn.Versions.Select(v => v.Version), p?.CheckInVersion);
        ServerVersions = With(Settings.Server.Versions.Select(v => v.Version), p?.ServerVersion);
        BuildVersions = BuildList(p?.Experience, p?.BuildVersion);
        // "" en tête : permet de ne pas installer de daemon
        DaemonVersions = ["", .. With(Settings.Daemons.Select(d => d.Version), p?.DaemonVersion)];
    }

    private IReadOnlyList<string> BuildList(string? experience, string? current) =>
        With(Settings.Builds.Where(b => string.Equals(b.Experience.Trim(), experience?.Trim(), StringComparison.OrdinalIgnoreCase))
            .Select(b => b.Version), current);

    /// <summary>Liste triée (versions décroissantes), en conservant la valeur actuelle même si elle a disparu des paramètres.</summary>
    private static IReadOnlyList<string> With(IEnumerable<string> items, string? current)
    {
        var list = items.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (!string.IsNullOrWhiteSpace(current) && !list.Contains(current, StringComparer.OrdinalIgnoreCase)) list.Add(current);
        list.Sort((a, b) => -VersionComparer.Instance.Compare(a, b));
        return list;
    }

    private bool _reloadingProfiles;

    private void ReloadProfiles(string? selectPath = null)
    {
        _reloadingProfiles = true;
        try
        {
            Profiles.Clear();
            foreach (var (path, profile) in _profileStore.LoadAll()) Profiles.Add(new ProfileEntry(path, profile.Name));
        }
        finally { _reloadingProfiles = false; }
        SelectEntrySilently(selectPath);
    }

    /// <summary>True si on peut abandonner le profil courant (enregistré, ou l'utilisateur accepte).</summary>
    public bool ConfirmDiscardChanges()
    {
        if (!IsDirty || Current is null) return true;
        var r = Dialogs.YesNoCancel($"Le profil « {Current.Name} » a été modifié. Enregistrer les modifications ?");
        if (r == MessageBoxResult.Cancel) return false;
        if (r == MessageBoxResult.Yes) return Save();
        IsDirty = false;
        return true;
    }

    // ---- Commandes profils ----
    private bool CanEditProfiles() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanEditProfiles))]
    private void New()
    {
        if (!ConfirmDiscardChanges()) return;
        var name = "Nouveau profil";
        for (var i = 2; File.Exists(_profileStore.PathFor(name)); i++) name = $"Nouveau profil {i}";
        SelectEntrySilently(null);
        SetCurrent(new Profile
        {
            Name = name,
            Experience = Settings.Experiences.FirstOrDefault()?.Name ?? ""
        }, null);
        IsDirty = true;
    }

    [RelayCommand(CanExecute = nameof(HasProfile))]
    private void Duplicate()
    {
        if (Current is null) return;
        var copy = Json.Clone(Current);
        var baseName = copy.Name + " (copie)";
        copy.Name = baseName;
        for (var i = 2; File.Exists(_profileStore.PathFor(copy.Name)); i++) copy.Name = $"{baseName} {i}";
        if (!ConfirmDiscardChanges()) return;
        SelectEntrySilently(null);
        SetCurrent(copy, null);
        IsDirty = true;
    }

    [RelayCommand(CanExecute = nameof(HasProfile))]
    private void SaveProfile() => Save();
    public IRelayCommand SaveCommand => SaveProfileCommand;

    private bool Save()
    {
        if (Current is null) return false;
        if (string.IsNullOrWhiteSpace(Current.Name)) { Dialogs.Error("Le profil doit avoir un nom."); return false; }
        var target = _profileStore.PathFor(Current.Name);
        var isOther = CurrentPath is null || !string.Equals(Path.GetFullPath(CurrentPath), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase);
        if (isOther && File.Exists(target) &&
            !Dialogs.Confirm($"Un profil nommé « {Current.Name} » existe déjà. L'écraser ?", icon: MessageBoxImage.Warning))
            return false;
        try
        {
            // si le profil déployé est renommé, on suit le renommage
            var oldName = CurrentPath is null ? null : Profiles.FirstOrDefault(p => p.Path == CurrentPath)?.Name;
            var path = _profileStore.Save(Current, CurrentPath);
            if (oldName is not null && oldName == Settings.LastDeployedProfile && oldName != Current.Name)
            {
                Settings.LastDeployedProfile = Current.Name;
                SaveSettings();
            }
            CurrentPath = path;
            IsDirty = false;
            ReloadProfiles(path);
            return true;
        }
        catch (Exception ex)
        {
            Dialogs.Error($"Échec de l'enregistrement : {ex.Message}");
            return false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanRevert))]
    private void Revert()
    {
        if (CurrentPath is null) { SetCurrent(null, null); return; }
        try { SetCurrent(Json.Load<Profile>(CurrentPath), CurrentPath); }
        catch (Exception ex) { Dialogs.Error(ex.Message); }
    }
    private bool CanRevert() => HasProfile && IsDirty;

    [RelayCommand(CanExecute = nameof(CanDelete))]
    private void Delete()
    {
        if (Current is null) return;
        if (!Dialogs.Confirm($"Supprimer définitivement le profil « {Current.Name} » ?", icon: MessageBoxImage.Warning)) return;
        try
        {
            if (CurrentPath is not null && File.Exists(CurrentPath)) File.Delete(CurrentPath);
        }
        catch (Exception ex) { Dialogs.Error($"Suppression impossible : {ex.Message}"); return; }
        IsDirty = false;
        SetCurrent(null, null);
        ReloadProfiles();
    }
    private bool CanDelete() => HasProfile && !IsBusy;

    [RelayCommand(CanExecute = nameof(CanEditProfiles))]
    private void Import()
    {
        var file = Dialogs.PickFile(null, "Profil (*.json)|*.json", "Importer un profil");
        if (file is null || !ConfirmDiscardChanges()) return;
        try
        {
            var p = Json.Load<Profile>(file);
            SelectEntrySilently(null);
            SetCurrent(p, null);
            IsDirty = true;   // l'utilisateur vérifie puis enregistre
        }
        catch (Exception ex) { Dialogs.Error($"Fichier de profil invalide : {ex.Message}"); }
    }

    [RelayCommand(CanExecute = nameof(HasProfile))]
    private void Export()
    {
        if (Current is null) return;
        var file = Dialogs.SaveFile(ProfileStore.SafeFileName(Current.Name) + ".json", "Profil (*.json)|*.json");
        if (file is null) return;
        try { Json.Save(file, Current); }
        catch (Exception ex) { Dialogs.Error(ex.Message); }
    }

    // ---- Paramètres ----
    [RelayCommand(CanExecute = nameof(CanEditProfiles))]
    private void OpenSettings()
    {
        var vm = new SettingsViewModel(Json.Clone(Settings), _settingsStore);
        var win = new SettingsWindow { DataContext = vm, Owner = Application.Current.MainWindow };
        if (win.ShowDialog() != true) return;

        Settings = vm.Settings;
        SaveSettings();
        OnPropertyChanged(nameof(Settings));
        OnPropertyChanged(nameof(DeployedInfo));

        var folder = _settingsStore.ResolveProfilesFolder(Settings);
        if (!string.Equals(folder, _profileStore.Folder, StringComparison.OrdinalIgnoreCase))
        {
            _profileStore = new ProfileStore(folder);
            ReloadProfiles(CurrentPath);
        }
        // listes déroulantes à jour, sans perdre les valeurs du profil
        var dirty = IsDirty;
        RefreshLists(Current);
        IsDirty = dirty;
    }

    private void SaveSettings()
    {
        try { _settingsStore.Save(Settings); }
        catch (Exception ex) { Dialogs.Error($"Échec de l'enregistrement des paramètres : {ex.Message}"); }
    }

    // ---- Deploy ----
    private bool CanDeploy() => HasProfile && !IsBusy;

    [RelayCommand(CanExecute = nameof(CanDeploy))]
    private async Task Deploy()
    {
        if (Current is null) return;
        if (IsDirty)
        {
            var r = Dialogs.YesNoCancel("Le profil a été modifié. L'enregistrer avant de déployer ?\n\n" +
                                        "Oui : enregistrer puis déployer\nNon : déployer sans enregistrer\nAnnuler : ne rien faire");
            if (r == MessageBoxResult.Cancel) return;
            if (r == MessageBoxResult.Yes && !Save()) return;
        }
        if (Current is null) return;

        var profile = Json.Clone(Current);
        var settings = Json.Clone(Settings);
        var processes = new RunningProcesses();
        var deploy = new DeployService(settings, new AdbClient(settings.AdbPath, settings.AdbInstallOptions), processes);

        InvalidateCheck();   // ce qui est en place va changer : un nouveau Check sera nécessaire
        Steps.Clear();
        IsBusy = true;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        try
        {
            var stage = SelectedDeployStage;
            var all = stage == DeployStage.All;

            // 1. Compatibilité (déploiement complet, ou vérification seule)
            if (all || stage == DeployStage.Compatibility)
            {
                var warnings = CompatibilityChecker.Check(profile, settings);
                if (warnings.Count > 0)
                {
                    Steps.Add(DeployStep.Done("Vérification des compatibilités", StepStatus.Warning, string.Join("\n", warnings)));
                    if (all && !Dialogs.Confirm("Incompatibilités détectées :\n\n• " + string.Join("\n• ", warnings) +
                                                "\n\nVoulez-vous poursuivre le déploiement ?", "Avertissement", MessageBoxImage.Warning))
                    {
                        Steps.Add(DeployStep.Done("Déploiement", StepStatus.Error, "Annulé par l'utilisateur."));
                        return;
                    }
                }
                else Steps.Add(DeployStep.Done("Vérification des compatibilités", StepStatus.Success, "Aucune incompatibilité détectée."));
            }

            // 2a. Programmes encore lancés depuis les dossiers à remplacer : proposer de les fermer
            var kinds = new (DeployStage Stage, ComponentKind Kind)[]
                { (DeployStage.Monitoring, ComponentKind.Monitoring), (DeployStage.CheckIn, ComponentKind.CheckIn), (DeployStage.Server, ComponentKind.Server) };
            var folders = kinds.Where(k => all || stage == k.Stage)
                .Select(k => settings.GetComponent(k.Kind)?.TargetFolder ?? "").Where(f => f != "").ToList();
            var running = await Task.Run(() => folders.SelectMany(processes.FindInFolder).DistinctBy(p => p.Pid).ToList());
            if (running.Count > 0 && Dialogs.Confirm(
                    "Ces programmes tournent encore et empêchent de remplacer leurs fichiers :\n\n• " + string.Join("\n• ", running) +
                    "\n\nLes fermer maintenant pour continuer le déploiement ?", "Programmes en cours d'exécution", MessageBoxImage.Warning))
            {
                var still = await Task.Run(() => processes.Kill(running, TimeSpan.FromSeconds(10)));
                Steps.Add(still.Count == 0
                    ? DeployStep.Done("Fermeture des programmes", StepStatus.Success, "Fermé(s) : " + string.Join(", ", running))
                    : DeployStep.Done("Fermeture des programmes", StepStatus.Error, "Impossible de fermer : " + string.Join(", ", still) +
                                      " (lancé(s) en administrateur ? fermez-les via le Gestionnaire des tâches)"));
            }

            // 2. Fichiers PC (toutes les étapes, ou celle choisie)
            var pcOk = true;
            foreach (var step in deploy.BuildFileSteps(profile, stage))
            {
                Steps.Add(step);
                pcOk &= await step.RunAsync(ct);
            }

            // 3. Casques : build de l'expérience puis daemon, sur les casques choisis dans la fenêtre
            var withBuild = all || stage == DeployStage.Headsets;
            var withDaemon = (all || stage == DeployStage.Daemon) && !string.IsNullOrWhiteSpace(profile.DaemonVersion);
            if (stage == DeployStage.Daemon && !withDaemon)
                Steps.Add(DeployStep.Done("Daemon", StepStatus.Skipped, "Aucune version de daemon choisie dans le profil."));
            if (withBuild || withDaemon)
            {
                var adb = new AdbClient(settings.AdbPath, settings.AdbInstallOptions);
                var hvm = new HeadsetViewModel(adb, profile, settings, withBuild, withDaemon);
                var hw = new HeadsetWindow { DataContext = hvm, Owner = Application.Current.MainWindow };
                hw.ShowDialog();
                if (hvm.Result is { Count: > 0 } devices)
                {
                    var headsetSteps = new List<DeployStep>();
                    if (withBuild) headsetSteps.AddRange(deploy.BuildInstallSteps(profile, devices));
                    if (withDaemon) headsetSteps.AddRange(deploy.BuildDaemonSteps(profile, devices));
                    foreach (var step in headsetSteps)
                    {
                        Steps.Add(step);
                        if (step.Execute is not null) await step.RunAsync(ct);
                    }
                }
                else Steps.Add(DeployStep.Done("Installation sur les casques", StepStatus.Skipped, "Étape ignorée."));
            }
            else if (all)
                Steps.Add(DeployStep.Done("Daemon", StepStatus.Skipped, "Aucune version de daemon choisie dans le profil."));

            // 4. Bilan
            var errors = Steps.Count(s => s.Status == StepStatus.Error);
            var title = all ? "Déploiement terminé" : $"{stage.Label()} : terminé";
            Steps.Add(errors == 0
                ? DeployStep.Done(title, StepStatus.Success, all
                    ? "Toutes les étapes se sont bien déroulées. Cliquez sur Check pour vérifier puis activer Launch."
                    : "Étape réussie.")
                : DeployStep.Done(title, StepStatus.Error, $"{errors} étape(s) en erreur."));

            // Launch possible dès que la partie PC d'un déploiement complet est OK
            // (les erreurs casques n'empêchent pas de lancer le serveur)
            if (all && pcOk)
            {
                Settings.LastDeployedProfile = profile.Name;
                SaveSettings();
                OnPropertyChanged(nameof(DeployedInfo));
            }
        }
        finally
        {
            IsBusy = false;
            _cts.Dispose();
            _cts = null;
        }
    }

    // ---- Check ----
    [RelayCommand(CanExecute = nameof(CanDeploy))]
    private async Task Check()
    {
        if (Current is null) return;
        InvalidateCheck();
        var profile = Json.Clone(Current);
        var settings = Json.Clone(Settings);
        var snapshot = Snapshot(Current);
        var checker = new CheckService(settings, new AdbClient(settings.AdbPath, settings.AdbInstallOptions));

        Steps.Clear();
        IsBusy = true;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        try
        {
            foreach (var step in checker.BuildLocalChecks(profile))
            {
                Steps.Add(step);
                await step.RunAsync(ct);
            }
            var searching = DeployStep.Done("Check : casques", StepStatus.Running, "Recherche des casques connectés…");
            Steps.Add(searching);
            var headsetSteps = await checker.BuildHeadsetChecksAsync(profile, ct);
            Steps.Remove(searching);
            foreach (var step in headsetSteps)
            {
                Steps.Add(step);
                if (step.Execute is not null) await step.RunAsync(ct);
            }

            var errors = Steps.Count(s => s.Status == StepStatus.Error);
            var warnings = Steps.Count(s => s.Status == StepStatus.Warning);
            if (errors == 0 && !ct.IsCancellationRequested)
            {
                _checkPassedUtc = DateTime.UtcNow;
                _checkedSnapshot = snapshot;
                Steps.Add(DeployStep.Done("Check réussi", StepStatus.Success,
                    $"Launch disponible pendant {Settings.LaunchValidityMinutes} min" + (warnings > 0 ? $" ({warnings} avertissement(s) à regarder)." : ".")));
            }
            else
                Steps.Add(DeployStep.Done("Check en échec", StepStatus.Error, $"{errors} contrôle(s) en erreur : Launch reste grisé."));
        }
        catch (OperationCanceledException)
        {
            Steps.Add(DeployStep.Done("Check", StepStatus.Error, "Annulé."));
        }
        finally
        {
            IsBusy = false;
            _cts.Dispose();
            _cts = null;
            RefreshLaunchState();
        }
    }

    // ---- Launch ----
    private bool CanLaunch() => HasProfile && !IsBusy && CheckIsValid;

    [RelayCommand(CanExecute = nameof(CanLaunch))]
    private async Task Launch()
    {
        if (Current is null) return;
        var launcher = new LaunchService(Json.Clone(Settings));
        Steps.Clear();
        IsBusy = true;
        try
        {
            var profile = Json.Clone(Current);
            foreach (var step in launcher.BuildLaunchSteps(profile))
            {
                Steps.Add(step);
                await step.RunAsync(CancellationToken.None);
            }
            // Daemon sur les casques branchés
            var adb = new AdbClient(Settings.AdbPath, Settings.AdbInstallOptions);
            foreach (var step in await launcher.BuildDaemonLaunchStepsAsync(profile, adb))
            {
                Steps.Add(step);
                if (step.Execute is not null) await step.RunAsync(CancellationToken.None);
            }
        }
        finally { IsBusy = false; }
    }

    [RelayCommand(CanExecute = nameof(IsBusy))]
    private void Cancel() => _cts?.Cancel();

    // ---- Parcourir ----
    [RelayCommand]
    private void BrowseVenue()
    {
        if (Current is null) return;
        var f = Dialogs.PickFile(Current.VenueSourceFile, title: "Fichier Venue source");
        if (f is not null) Current.VenueSourceFile = f;
    }

    [RelayCommand]
    private void BrowseConfig()
    {
        if (Current is null) return;
        var f = Dialogs.PickFolder(Current.ConfigSourceFolder, "Dossier source des configs");
        if (f is not null) Current.ConfigSourceFolder = f;
    }
}
