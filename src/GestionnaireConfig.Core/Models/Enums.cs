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
    Build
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

public static class EnumLabels
{
    public static string Label(this ComponentKind kind) => kind switch
    {
        ComponentKind.Monitoring => "Monitoring",
        ComponentKind.CheckIn => "Check-in",
        ComponentKind.Server => "Serveur",
        ComponentKind.Build => "Build",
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
