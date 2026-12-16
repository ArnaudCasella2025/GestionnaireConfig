using GestionnaireConfig.Core.Models;

namespace GestionnaireConfig.Core.Services;

public sealed class LaunchService
{
    private readonly AppSettings _settings;
    private readonly IAppLauncher _launcher;

    public LaunchService(AppSettings settings, IAppLauncher? launcher = null)
    {
        _settings = settings;
        _launcher = launcher ?? new AppLauncher();
    }

    /// <summary>Lance Serveur, Monitoring puis Check-in depuis leurs dossiers cibles.</summary>
    public List<DeployStep> BuildLaunchSteps(Profile p) =>
    [
        Step(ComponentKind.Server, p.ServerVersion),
        Step(ComponentKind.Monitoring, p.MonitoringVersion),
        Step(ComponentKind.CheckIn, p.CheckInVersion),
    ];

    private DeployStep Step(ComponentKind kind, string version) => new($"Lancement {kind.Label()}", _ =>
    {
        var comp = _settings.GetComponent(kind)!;
        if (string.IsNullOrWhiteSpace(comp.TargetFolder))
            throw new InvalidOperationException($"Dossier local de {kind.Label()} non configuré.");
        var v = comp.Find(version) ?? throw new InvalidOperationException($"Version {version} de {kind.Label()} absente des paramètres.");
        if (string.IsNullOrWhiteSpace(v.ExeName))
            throw new InvalidOperationException($"Nom de l'exécutable non renseigné pour {kind.Label()} {v.Version}.");
        var exe = Path.Combine(comp.TargetFolder, v.ExeName);
        if (!File.Exists(exe)) throw new FileNotFoundException($"Exécutable introuvable : {exe}");
        _launcher.Start(exe, Path.GetDirectoryName(exe)!);
        return Task.FromResult(StepOutcome.Ok($"{exe} lancé."));
    });
}
