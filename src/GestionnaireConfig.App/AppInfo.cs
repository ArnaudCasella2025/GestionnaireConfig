using System.Reflection;

namespace GestionnaireConfig.App;

public static class AppInfo
{
    /// <summary>Version affichée (renseignée par la CI depuis le tag de la Release, ex. « 1.0.3 »).</summary>
    public static string Version { get; } =
        Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "dev";

    public static string Label => "v" + Version;
}
