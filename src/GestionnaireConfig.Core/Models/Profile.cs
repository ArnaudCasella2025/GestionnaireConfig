namespace GestionnaireConfig.Core.Models;

/// <summary>Un profil = un ensemble cohérent de fichiers/versions à déployer.</summary>
public sealed class Profile : Observable
{
    private string _name = "Nouveau profil";
    private string _venueSourceFile = "";
    private string _experience = "";
    private DeviceType _device = DeviceType.PICO;
    private string _configSourceFolder = "";
    private string _monitoringVersion = "";
    private string _checkInVersion = "";
    private string _serverVersion = "";
    private string _buildVersion = "";
    private string _daemonVersion = "";

    public string Name { get => _name; set => Set(ref _name, value ?? ""); }

    /// <summary>Fichier Venue source.</summary>
    public string VenueSourceFile { get => _venueSourceFile; set => Set(ref _venueSourceFile, value ?? ""); }

    /// <summary>Expérience / application casque concernée.</summary>
    public string Experience { get => _experience; set => Set(ref _experience, value ?? ""); }

    public DeviceType Device { get => _device; set => Set(ref _device, value); }

    /// <summary>Dossier source des configs.</summary>
    public string ConfigSourceFolder { get => _configSourceFolder; set => Set(ref _configSourceFolder, value ?? ""); }

    public string MonitoringVersion { get => _monitoringVersion; set => Set(ref _monitoringVersion, value ?? ""); }
    public string CheckInVersion { get => _checkInVersion; set => Set(ref _checkInVersion, value ?? ""); }
    public string ServerVersion { get => _serverVersion; set => Set(ref _serverVersion, value ?? ""); }

    /// <summary>Version du build (APK) de l'expérience sélectionnée.</summary>
    public string BuildVersion { get => _buildVersion; set => Set(ref _buildVersion, value ?? ""); }

    /// <summary>Version du daemon (APK installé sur les casques après le build).</summary>
    public string DaemonVersion { get => _daemonVersion; set => Set(ref _daemonVersion, value ?? ""); }

    public string? GetVersion(ComponentKind kind) => kind switch
    {
        ComponentKind.Monitoring => MonitoringVersion,
        ComponentKind.CheckIn => CheckInVersion,
        ComponentKind.Server => ServerVersion,
        ComponentKind.Build => BuildVersion,
        ComponentKind.Daemon => DaemonVersion,
        _ => null
    };
}
