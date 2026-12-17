namespace GestionnaireConfig.Core.Models;

public enum DeviceType
{
    HTC,
    PICO
}

/// <summary>Composants versionnés d'un profil.</summary>
public enum ComponentKind
{
    Monitoring,
    CheckIn,
    Server,
    Build,
    Daemon
}

public enum VersionOperator
{
    /// <summary>N'importe quelle version (uniquement côté condition).</summary>
    Any,
    Equal,
    NotEqual,
    GreaterOrEqual,
    Greater,
    LessOrEqual,
    Less
}

/// <summary>Étape(s) exécutée(s) par le bouton Deploy.</summary>
public enum DeployStage
{
    All,
    Compatibility,
    Venue,
    Configs,
    Monitoring,
    CheckIn,
    Server,
    Headsets,
    Daemon
}

public static class EnumLabels
{
    public static string Label(this DeployStage stage) => stage switch
    {
        DeployStage.All => "Tout déployer",
        DeployStage.Compatibility => "Vérification des compatibilités",
        DeployStage.Venue => "Venue uniquement",
        DeployStage.Configs => "Configs uniquement",
        DeployStage.Monitoring => "Monitoring uniquement",
        DeployStage.CheckIn => "Check-in uniquement",
        DeployStage.Server => "Serveur uniquement",
        DeployStage.Headsets => "Casques : build (APK) uniquement",
        DeployStage.Daemon => "Casques : daemon uniquement",
        _ => stage.ToString()
    };

    public static string Label(this ComponentKind kind) => kind switch
    {
        ComponentKind.Monitoring => "Monitoring",
        ComponentKind.CheckIn => "Check-in",
        ComponentKind.Server => "Serveur",
        ComponentKind.Build => "Build",
        ComponentKind.Daemon => "Daemon",
        _ => kind.ToString()
    };

    public static string Symbol(this VersionOperator op) => op switch
    {
        VersionOperator.Any => "*",
        VersionOperator.Equal => "=",
        VersionOperator.NotEqual => "≠",
        VersionOperator.GreaterOrEqual => "≥",
        VersionOperator.Greater => ">",
        VersionOperator.LessOrEqual => "≤",
        VersionOperator.Less => "<",
        _ => op.ToString()
    };
}
