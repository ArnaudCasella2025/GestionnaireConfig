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

    /// <summary>Démarre le daemon du profil sur chaque casque connecté et prêt (rien si aucun daemon dans le profil).</summary>
    public async Task<List<DeployStep>> BuildDaemonLaunchStepsAsync(Profile p, IAdbClient adb, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(p.DaemonVersion)) return [];
        string package;
        try
        {
            var daemon = _settings.FindDaemon(p.DaemonVersion)
                         ?? throw new InvalidOperationException($"Daemon {p.DaemonVersion} absent des paramètres.");
            package = new DeployService(_settings, adb).ResolvePackageName(daemon).Package;
        }
        catch (Exception ex) { return [DeployStep.Done("Lancement du daemon", StepStatus.Error, ex.Message)]; }

        var command = (string.IsNullOrWhiteSpace(_settings.DaemonLaunchCommand) ? AppSettings.DefaultDaemonLaunchCommand : _settings.DaemonLaunchCommand)
            .Replace("{package}", package);
        command = new DaemonCommand { Command = command }.ShellCommand;   // « adb shell » facultatif

        IReadOnlyList<AdbDevice> devices;
        try { devices = await adb.GetDevicesAsync(ct); }
        catch (Exception ex) { return [DeployStep.Done("Lancement du daemon", StepStatus.Error, ex.Message)]; }
        var ready = devices.Where(d => d.IsReady).ToList();
        if (ready.Count == 0)
            return [DeployStep.Done("Lancement du daemon", StepStatus.Warning, "Aucun casque connecté : daemon non lancé.")];

        return ready.Select(d =>
        {
            var label = string.IsNullOrWhiteSpace(d.Model) ? d.Serial : $"{d.Model} [{d.Serial}]";
            return new DeployStep($"Casque {label} : lancement du daemon", async ct2 =>
            {
                try { await adb.ShellAsync(d.Serial, command, ct2); }
                catch (InvalidOperationException ex) { throw new InvalidOperationException($"{command} → {DeployService.ShortError(ex.Message)}"); }
                return StepOutcome.Ok($"{package} lancé.");
            });
        }).ToList();
    }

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
