using System.Collections.ObjectModel;

namespace GestionnaireConfig.Core.Models;

/// <summary>Une version d'une application PC (monitoring, check-in, serveur).</summary>
public sealed class AppVersion : Observable
{
    private string _version = "";
    private string _driveFolder = "";
    private string _exeName = "";

    public string Version { get => _version; set => Set(ref _version, value ?? ""); }
    /// <summary>Dossier de cette version sur le drive.</summary>
    public string DriveFolder { get => _driveFolder; set => Set(ref _driveFolder, value ?? ""); }
    /// <summary>Nom de l'exécutable (relatif au dossier cible).</summary>
    public string ExeName { get => _exeName; set => Set(ref _exeName, value ?? ""); }
}

/// <summary>Paramètres d'une application PC : dossier local cible + versions disponibles.</summary>
public sealed class ComponentSettings : Observable
{
    private string _targetFolder = "";

    public string TargetFolder { get => _targetFolder; set => Set(ref _targetFolder, value ?? ""); }
    public ObservableCollection<AppVersion> Versions { get; set; } = new();

    public AppVersion? Find(string? version) =>
        string.IsNullOrWhiteSpace(version) ? null
        : Versions.FirstOrDefault(v => string.Equals(v.Version.Trim(), version.Trim(), StringComparison.OrdinalIgnoreCase));
}

public sealed class ExperienceDefinition : Observable
{
    private string _name = "";
    public string Name { get => _name; set => Set(ref _name, value ?? ""); }
}

/// <summary>Une version (APK) d'une expérience à installer sur les casques.</summary>
public sealed class BuildVersion : Observable
{
    private string _experience = "";
    private string _version = "";
    private string _driveFolder = "";
    private string _apkName = "";
    private string _packageOverride = "";

    public string Experience { get => _experience; set => Set(ref _experience, value ?? ""); }
    public string Version { get => _version; set => Set(ref _version, value ?? ""); }
    public string DriveFolder { get => _driveFolder; set => Set(ref _driveFolder, value ?? ""); }
    public string ApkName { get => _apkName; set => Set(ref _apkName, value ?? ""); }
    /// <summary>
    /// Nom du package Android (rempli depuis l'APK dans les paramètres). Au déploiement, l'APK fait foi ;
    /// cette valeur sert de secours si l'APK est illisible. (Nom JSON conservé pour compatibilité.)
    /// </summary>
    public string PackageOverride { get => _packageOverride; set => Set(ref _packageOverride, value ?? ""); }

    public string ApkPath => Path.Combine(DriveFolder, ApkName);
}

/// <summary>Commande « adb shell … » exécutée sur chaque casque après l'installation du daemon.</summary>
public sealed class DaemonCommand : Observable
{
    private bool _required = true;
    private string _command = "";

    /// <summary>Obligatoire : un échec met l'étape en erreur (sinon simple avertissement).</summary>
    public bool Required { get => _required; set => Set(ref _required, value); }
    /// <summary>Commande passée à « adb shell » (le préfixe « adb shell » éventuel est ignoré).</summary>
    public string Command { get => _command; set => Set(ref _command, value ?? ""); }

    public string ShellCommand
    {
        get
        {
            var c = Command.Trim();
            if (c.StartsWith("adb ", StringComparison.OrdinalIgnoreCase)) c = c[4..].TrimStart();
            if (c.StartsWith("shell ", StringComparison.OrdinalIgnoreCase)) c = c[6..].TrimStart();
            return c;
        }
    }

    public static List<DaemonCommand> Defaults() =>
    [
        new() { Required = false, Command = "dpm set-device-owner com.LucidRealities.Daemon/com.lucidrealities.daemon.DaemonAdminReceiver" },
        new() { Command = "appops set com.LucidRealities.Daemon SYSTEM_ALERT_WINDOW allow" },
        new() { Command = "appops set com.LucidRealities.Daemon GET_USAGE_STATS allow" },
        new() { Command = "settings put secure accessibility_enabled 1" },
        new() { Command = "settings put secure enabled_accessibility_services com.LucidRealities.Daemon/com.lucidrealities.daemon.DaemonAccessibilityService" },
    ];
}

/// <summary>
/// Règle : SI [Composant source] [op] [version] ALORS [Composant cible] doit être [op] [version].
/// Pour un composant Build, l'expérience peut être précisée (vide = toutes).
/// </summary>
public sealed class CompatibilityRule : Observable
{
    private bool _enabled = true;
    private ComponentKind _sourceComponent = ComponentKind.Monitoring;
    private string _sourceExperience = "";
    private VersionOperator _sourceOperator = VersionOperator.Equal;
    private string _sourceVersion = "";
    private ComponentKind _targetComponent = ComponentKind.Server;
    private string _targetExperience = "";
    private VersionOperator _targetOperator = VersionOperator.GreaterOrEqual;
    private string _targetVersion = "";
    private string _comment = "";

    public bool Enabled { get => _enabled; set => Set(ref _enabled, value); }
    public ComponentKind SourceComponent
    {
        get => _sourceComponent;
        set { if (Set(ref _sourceComponent, value) && value != ComponentKind.Build) SourceExperience = ""; }
    }
    public string SourceExperience { get => _sourceExperience; set => Set(ref _sourceExperience, value ?? ""); }
    public VersionOperator SourceOperator { get => _sourceOperator; set => Set(ref _sourceOperator, value); }
    public string SourceVersion { get => _sourceVersion; set => Set(ref _sourceVersion, value ?? ""); }
    public ComponentKind TargetComponent
    {
        get => _targetComponent;
        set { if (Set(ref _targetComponent, value) && value != ComponentKind.Build) TargetExperience = ""; }
    }
    public string TargetExperience { get => _targetExperience; set => Set(ref _targetExperience, value ?? ""); }
    public VersionOperator TargetOperator { get => _targetOperator; set => Set(ref _targetOperator, value); }
    public string TargetVersion { get => _targetVersion; set => Set(ref _targetVersion, value ?? ""); }
    public string Comment { get => _comment; set => Set(ref _comment, value ?? ""); }
}

public sealed class AppSettings : Observable
{
    private string _adbPath = "adb";
    private string _adbInstallOptions = "-r -g";
    private string _profilesFolder = "";
    private string _venueTargetHtc = "";
    private string _venueTargetPico = "";
    private string _venueTargetFileName = "";
    private string _configRoot = "";
    private string _lastDeployedProfile = "";
    private int _launchValidityMinutes = 15;
    private string _daemonLaunchCommand = DefaultDaemonLaunchCommand;

    public const string DefaultDaemonLaunchCommand = "monkey -p {package} -c android.intent.category.LAUNCHER 1";

    /// <summary>Chemin de adb.exe (ou "adb" s'il est dans le PATH).</summary>
    public string AdbPath { get => _adbPath; set => Set(ref _adbPath, value ?? ""); }
    /// <summary>Options passées à "adb install".</summary>
    public string AdbInstallOptions { get => _adbInstallOptions; set => Set(ref _adbInstallOptions, value ?? ""); }
    /// <summary>Dossier des profils (vide = dossier par défaut dans %AppData%).</summary>
    public string ProfilesFolder { get => _profilesFolder; set => Set(ref _profilesFolder, value ?? ""); }

    /// <summary>Dossier cible du fichier Venue pour HTC.</summary>
    public string VenueTargetHtc { get => _venueTargetHtc; set => Set(ref _venueTargetHtc, value ?? ""); }
    /// <summary>Dossier cible du fichier Venue pour PICO.</summary>
    public string VenueTargetPico { get => _venueTargetPico; set => Set(ref _venueTargetPico, value ?? ""); }
    /// <summary>Nom du fichier Venue une fois copié (vide = nom d'origine).</summary>
    public string VenueTargetFileName { get => _venueTargetFileName; set => Set(ref _venueTargetFileName, value ?? ""); }

    public ObservableCollection<ExperienceDefinition> Experiences { get; set; } = new();

    /// <summary>Dossier racine des configs ; la cible est ConfigRoot\NomDeLExperience.</summary>
    public string ConfigRoot { get => _configRoot; set => Set(ref _configRoot, value ?? ""); }

    public ComponentSettings Monitoring { get; set; } = new();
    public ComponentSettings CheckIn { get; set; } = new();
    public ComponentSettings Server { get; set; } = new();

    public ObservableCollection<BuildVersion> Builds { get; set; } = new();
    public ObservableCollection<CompatibilityRule> CompatibilityRules { get; set; } = new();

    /// <summary>Versions du daemon (APK commun à toutes les expériences ; la colonne Expérience n'est pas utilisée).</summary>
    public ObservableCollection<BuildVersion> Daemons { get; set; } = new();
    /// <summary>Droits accordés au daemon sur chaque casque, après son installation.</summary>
    public ObservableCollection<DaemonCommand> DaemonCommands { get; set; } = new(DaemonCommand.Defaults());

    /// <summary>Commande « adb shell » qui démarre le daemon sur un casque au Launch ({package} = package lu dans l'APK).</summary>
    public string DaemonLaunchCommand { get => _daemonLaunchCommand; set => Set(ref _daemonLaunchCommand, value ?? ""); }

    public BuildVersion? FindDaemon(string? version) =>
        Daemons.FirstOrDefault(d => string.Equals(d.Version.Trim(), version?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Durée pendant laquelle Launch reste disponible après un Check réussi.</summary>
    public int LaunchValidityMinutes { get => _launchValidityMinutes; set => Set(ref _launchValidityMinutes, Math.Clamp(value, 1, 24 * 60)); }

    /// <summary>Nom du dernier profil déployé avec succès (pour activer "Launch" au redémarrage).</summary>
    public string LastDeployedProfile { get => _lastDeployedProfile; set => Set(ref _lastDeployedProfile, value ?? ""); }

    public ComponentSettings? GetComponent(ComponentKind kind) => kind switch
    {
        ComponentKind.Monitoring => Monitoring,
        ComponentKind.CheckIn => CheckIn,
        ComponentKind.Server => Server,
        _ => null
    };

    public string GetVenueTarget(DeviceType device) => device == DeviceType.HTC ? VenueTargetHtc : VenueTargetPico;

    public BuildVersion? FindBuild(string? experience, string? version) =>
        Builds.FirstOrDefault(b =>
            string.Equals(b.Experience.Trim(), experience?.Trim(), StringComparison.OrdinalIgnoreCase) &&
            string.Equals(b.Version.Trim(), version?.Trim(), StringComparison.OrdinalIgnoreCase));
}
