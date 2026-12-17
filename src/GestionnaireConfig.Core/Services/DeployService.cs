using GestionnaireConfig.Core.Models;

namespace GestionnaireConfig.Core.Services;

/// <summary>Construit les étapes de déploiement d'un profil.</summary>
public sealed class DeployService
{
    private readonly AppSettings _settings;
    private readonly IAdbClient _adb;
    private readonly IRunningProcesses? _processes;

    public DeployService(AppSettings settings, IAdbClient adb, IRunningProcesses? processes = null)
    {
        _processes = processes;
        _settings = settings;
        _adb = adb;
    }

    /// <summary>Étapes "PC" : Venue, Configs, Monitoring, Check-in, Serveur.</summary>
    public List<DeployStep> BuildFileSteps(Profile profile) => BuildFileSteps(profile, DeployStage.All);

    /// <summary>Étapes PC correspondant à la sélection (toutes, ou une seule ; aucune pour Compatibilité/Casques).</summary>
    public List<DeployStep> BuildFileSteps(Profile profile, DeployStage stage)
    {
        var all = new (DeployStage Stage, DeployStep Step)[]
        {
            (DeployStage.Venue, new DeployStep($"Venue ({profile.Device})", _ => Task.FromResult(DeployVenue(profile)))),
            (DeployStage.Configs, new DeployStep("Configs", (report, ct) => Task.FromResult(DeployConfigs(profile, ct, report)))),
            (DeployStage.Monitoring, new DeployStep("Monitoring", (report, ct) => Task.FromResult(DeployApp(ComponentKind.Monitoring, profile.MonitoringVersion, ct, report)))),
            (DeployStage.CheckIn, new DeployStep("Check-in", (report, ct) => Task.FromResult(DeployApp(ComponentKind.CheckIn, profile.CheckInVersion, ct, report)))),
            (DeployStage.Server, new DeployStep("Serveur", (report, ct) => Task.FromResult(DeployApp(ComponentKind.Server, profile.ServerVersion, ct, report)))),
        };
        return all.Where(x => stage == DeployStage.All || x.Stage == stage).Select(x => x.Step).ToList();
    }

    public StepOutcome DeployVenue(Profile p)
    {
        var target = _settings.GetVenueTarget(p.Device);
        if (string.IsNullOrWhiteSpace(target))
            throw new InvalidOperationException($"Emplacement Venue {p.Device} non configuré dans les paramètres.");
        var dest = FileOperations.CopyFileToFolder(p.VenueSourceFile, target, _settings.VenueTargetFileName);
        return StepOutcome.Ok($"Copié vers {dest}");
    }

    public StepOutcome DeployConfigs(Profile p, CancellationToken ct, Action<string>? report = null)
    {
        if (string.IsNullOrWhiteSpace(_settings.ConfigRoot))
            throw new InvalidOperationException("Emplacement du dossier de config non configuré dans les paramètres.");
        if (string.IsNullOrWhiteSpace(p.Experience))
            throw new InvalidOperationException("Aucune expérience sélectionnée dans le profil.");
        var target = Path.Combine(_settings.ConfigRoot, ProfileStore.SafeFileName(p.Experience));
        var n = FileOperations.CopyDirectoryContents(p.ConfigSourceFolder, target, ct, report);
        var msg = $"{n} fichier(s) copié(s) vers {target}";

        // PackageVersion de config.global.json = version de build du profil (dans la copie uniquement, jamais sur le drive)
        var globals = ConfigPatcher.FindGlobalConfigs(target);
        if (globals.Count == 0)
            return StepOutcome.Warn(msg + $" — attention : {ConfigPatcher.GlobalConfigFileName} introuvable, {ConfigPatcher.PackageVersionField} non mis à jour.");
        if (string.IsNullOrWhiteSpace(p.BuildVersion))
            return StepOutcome.Warn(msg + $" — attention : aucune version de build dans le profil, {ConfigPatcher.PackageVersionField} non modifié.");
        var missing = new List<string>();
        foreach (var file in globals)
            if (ConfigPatcher.SetField(file, ConfigPatcher.PackageVersionField, p.BuildVersion) == 0)
                missing.Add(Path.GetRelativePath(target, file));
        if (missing.Count > 0)
            return StepOutcome.Warn(msg + $" — attention : champ {ConfigPatcher.PackageVersionField} absent de {string.Join(", ", missing)}.");
        return StepOutcome.Ok(msg + $" — {ConfigPatcher.PackageVersionField} = {p.BuildVersion}" +
                              (globals.Count > 1 ? $" ({globals.Count} fichiers {ConfigPatcher.GlobalConfigFileName})" : ""));
    }

    public StepOutcome DeployApp(ComponentKind kind, string version, CancellationToken ct, Action<string>? report = null)
    {
        var comp = _settings.GetComponent(kind)!;
        var v = ResolveAppVersion(kind, version);
        // Vérifications AVANT de vider la cible : on ne détruit rien si la source est absente.
        if (string.IsNullOrWhiteSpace(v.DriveFolder))
            throw new InvalidOperationException($"Emplacement drive de la version {v.Version} non configuré.");
        if (!Directory.Exists(v.DriveFolder))
            throw new DirectoryNotFoundException($"Dossier drive introuvable : {v.DriveFolder}");
        FileOperations.EnsureSafeToClear(comp.TargetFolder);
        if (FileOperations.IsSameOrInside(comp.TargetFolder, v.DriveFolder) || FileOperations.IsSameOrInside(v.DriveFolder, comp.TargetFolder))
            throw new InvalidOperationException("Le dossier cible et le dossier drive se chevauchent.");

        // Un programme lancé depuis la cible empêche de la vider (« Access denied ») : on s'arrête AVANT de supprimer quoi que ce soit.
        var running = (_processes?.FindInFolder(comp.TargetFolder) ?? []).Where(r => r.Confirmed).ToList();
        if (running.Count > 0)
            throw new InvalidOperationException($"Programme(s) en cours d'exécution depuis {comp.TargetFolder} : {string.Join(", ", running)}. " +
                                                "Fermez-le(s) (Gestionnaire des tâches si aucune fenêtre) puis relancez l'étape. Rien n'a été supprimé.");

        int n;
        try
        {
            FileOperations.ClearDirectory(comp.TargetFolder, report);
            n = FileOperations.CopyDirectoryContents(v.DriveFolder, comp.TargetFolder, ct, report);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new UnauthorizedAccessException(ex.Message + " — Fichier verrouillé : le programme tourne peut-être encore (vérifiez le Gestionnaire des tâches), " +
                                                  "ou un antivirus / « Accès contrôlé aux dossiers » bloque l'écriture. Le dossier cible peut être incomplet : relancez l'étape.", ex);
        }
        var msg = $"Version {v.Version} : {n} fichier(s) copié(s) vers {comp.TargetFolder}";
        if (!string.IsNullOrWhiteSpace(v.ExeName) && !File.Exists(Path.Combine(comp.TargetFolder, v.ExeName)))
            return StepOutcome.Warn(msg + $" — attention : {v.ExeName} introuvable après copie.");
        return StepOutcome.Ok(msg);
    }

    public AppVersion ResolveAppVersion(ComponentKind kind, string version)
    {
        if (string.IsNullOrWhiteSpace(version))
            throw new InvalidOperationException($"Aucune version de {kind.Label()} sélectionnée dans le profil.");
        var comp = _settings.GetComponent(kind)!;
        if (string.IsNullOrWhiteSpace(comp.TargetFolder))
            throw new InvalidOperationException($"Dossier local de {kind.Label()} non configuré dans les paramètres.");
        return comp.Find(version)
               ?? throw new InvalidOperationException($"Version {version} de {kind.Label()} absente des paramètres.");
    }

    public BuildVersion ResolveBuild(Profile p) =>
        _settings.FindBuild(p.Experience, p.BuildVersion)
        ?? throw new InvalidOperationException($"Build {p.BuildVersion} de {p.Experience} absent des paramètres.");

    /// <summary>
    /// Package à désinstaller : lu dans l'APK (qui fait foi) ; le champ Package des paramètres
    /// sert de secours si l'APK est illisible. Note = précision affichée dans le journal.
    /// </summary>
    public (string Package, string Note) ResolvePackageName(BuildVersion build)
    {
        var configured = build.PackageOverride.Trim();
        try
        {
            var fromApk = ApkReader.ReadPackageName(build.ApkPath);
            var note = configured.Length > 0 && configured != fromApk
                ? $" — attention : les paramètres indiquaient {configured}, la valeur de l'APK est utilisée"
                : "";
            return (fromApk, note);
        }
        catch (Exception ex) when (configured.Length > 0)
        {
            return (configured, $" — lu dans les paramètres (APK illisible : {ex.Message})");
        }
    }

    /// <summary>
    /// Étapes d'installation sur les casques : lecture du package, puis pour chaque casque
    /// désinstallation de l'ancienne app puis installation de la nouvelle.
    /// </summary>
    public List<DeployStep> BuildInstallSteps(Profile profile, IEnumerable<AdbDevice> devices)
    {
        string? package = null;
        string? apk = null;
        var steps = new List<DeployStep>
        {
            new("Lecture du package APK", _ =>
            {
                var build = ResolveBuild(profile);
                if (!File.Exists(build.ApkPath)) throw new FileNotFoundException($"APK introuvable : {build.ApkPath}");
                apk = build.ApkPath;
                (package, var note) = ResolvePackageName(build);
                var msg = $"{package}  ({Path.GetFileName(apk)}){note}";
                return Task.FromResult(note.Length > 0 ? StepOutcome.Warn(msg) : StepOutcome.Ok(msg));
            })
        };

        foreach (var d in devices)
        {
            var label = string.IsNullOrWhiteSpace(d.Model) ? d.Serial : $"{d.Model} [{d.Serial}]";
            steps.Add(new DeployStep($"Casque {label} : désinstallation", async ct =>
            {
                if (package is null) throw new InvalidOperationException("Package inconnu (étape précédente en erreur).");
                if (!await _adb.IsPackageInstalledAsync(d.Serial, package, ct))
                    return StepOutcome.Ok($"{package} n'était pas installé.");
                await _adb.UninstallAsync(d.Serial, package, ct);
                return StepOutcome.Ok($"{package} désinstallé.");
            }));
            steps.Add(new DeployStep($"Casque {label} : installation", async ct =>
            {
                if (apk is null) throw new InvalidOperationException("APK inconnu (étape précédente en erreur).");
                await _adb.InstallAsync(d.Serial, apk, ct);
                return StepOutcome.Ok($"{Path.GetFileName(apk)} installé.");
            }));
        }
        return steps;
    }

    /// <summary>
    /// Étapes du daemon, après le build : lecture du package, puis pour chaque casque installation
    /// (mise à jour sur place, sans désinstaller : un daemon « device owner » ne peut pas être désinstallé)
    /// et ouverture des droits (commandes adb shell des paramètres).
    /// </summary>
    public List<DeployStep> BuildDaemonSteps(Profile profile, IEnumerable<AdbDevice> devices)
    {
        if (string.IsNullOrWhiteSpace(profile.DaemonVersion))
            return [DeployStep.Done("Daemon", StepStatus.Skipped, "Aucune version de daemon choisie dans le profil : étape ignorée.")];

        string? package = null;
        string? apk = null;
        var steps = new List<DeployStep>
        {
            new("Daemon : lecture du package", _ =>
            {
                var daemon = _settings.FindDaemon(profile.DaemonVersion)
                             ?? throw new InvalidOperationException($"Daemon {profile.DaemonVersion} absent des paramètres.");
                if (!File.Exists(daemon.ApkPath)) throw new FileNotFoundException($"APK du daemon introuvable : {daemon.ApkPath}");
                apk = daemon.ApkPath;
                (package, var note) = ResolvePackageName(daemon);
                var msg = $"{package}  ({Path.GetFileName(apk)}){note}";
                return Task.FromResult(note.Length > 0 ? StepOutcome.Warn(msg) : StepOutcome.Ok(msg));
            })
        };

        var commands = _settings.DaemonCommands.Where(c => c.ShellCommand.Length > 0).ToList();
        foreach (var d in devices)
        {
            var label = string.IsNullOrWhiteSpace(d.Model) ? d.Serial : $"{d.Model} [{d.Serial}]";
            var installed = false;
            steps.Add(new DeployStep($"Casque {label} : installation du daemon", async ct =>
            {
                if (apk is null || package is null) throw new InvalidOperationException("APK du daemon inconnu (étape précédente en erreur).");
                InvalidOperationException first;
                try
                {
                    await _adb.InstallAsync(d.Serial, apk, ct);
                    installed = true;
                    return StepOutcome.Ok($"{Path.GetFileName(apk)} installé.");
                }
                catch (InvalidOperationException ex) { first = ex; }
                if (!await _adb.IsPackageInstalledAsync(d.Serial, package, ct)) throw first;
                // Mise à jour refusée (signature différente, version plus ancienne…) : on désinstalle puis réinstalle.
                try { await _adb.UninstallAsync(d.Serial, package, ct); }
                catch (InvalidOperationException ex)
                {
                    throw new InvalidOperationException($"{first.Message} — et désinstallation impossible ({ex.Message}). " +
                                                        "Si le daemon est « device owner », retirez-le d'abord (réinitialisation du casque ou dpm remove-active-admin).");
                }
                await _adb.InstallAsync(d.Serial, apk, ct);
                installed = true;
                return StepOutcome.Warn($"{Path.GetFileName(apk)} installé après désinstallation de l'ancienne version ({first.Message}).");
            }));
            steps.Add(new DeployStep($"Casque {label} : droits du daemon", async ct =>
            {
                if (!installed) throw new InvalidOperationException("Daemon non installé (étape précédente en erreur).");
                if (commands.Count == 0) return StepOutcome.Warn("Aucune commande de droits configurée dans les paramètres.");
                var failedRequired = new List<string>();
                var failedOptional = new List<string>();
                var notes = new List<string>();
                foreach (var c in commands)
                {
                    try { await _adb.ShellAsync(d.Serial, c.ShellCommand, ct); }
                    catch (InvalidOperationException ex)
                    {
                        var already = await AlreadyDeviceOwnerAsync(d.Serial, c.ShellCommand, ex.Message, ct);
                        if (already is not null) { notes.Add(already); continue; }
                        var line = $"{c.ShellCommand} → {ShortError(ex.Message)}";
                        (c.Required ? failedRequired : failedOptional).Add(line);
                    }
                }
                var ok = commands.Count - failedRequired.Count - failedOptional.Count;
                var summary = $"{ok}/{commands.Count} commande(s) réussie(s)." + (notes.Count > 0 ? " " + string.Join(" ", notes) : "");
                if (failedRequired.Count > 0)
                    throw new InvalidOperationException(summary + " Échec (obligatoire) : " + string.Join(" | ", failedRequired) +
                        (failedOptional.Count > 0 ? " — Échec (facultatif) : " + string.Join(" | ", failedOptional) : ""));
                if (failedOptional.Count > 0)
                    return StepOutcome.Warn(summary + " Facultatif non appliqué : " + string.Join(" | ", failedOptional));
                return StepOutcome.Ok(summary);
            }));
        }
        return steps;
    }

    /// <summary>
    /// « dpm set-device-owner » refusé parce qu'un device owner existe déjà : si c'est bien notre app, l'objectif est atteint.
    /// Renvoie une note (succès) ou null (vrai échec).
    /// </summary>
    private async Task<string?> AlreadyDeviceOwnerAsync(string serial, string command, string error, CancellationToken ct)
    {
        var m = System.Text.RegularExpressions.Regex.Match(command, @"set-device-owner\s+(?:--user\s+\S+\s+)?([\w.]+)/");
        if (!m.Success || !error.Contains("already", StringComparison.OrdinalIgnoreCase)) return null;
        var package = m.Groups[1].Value;
        try
        {
            var policy = await _adb.ShellAsync(serial, "dumpsys device_policy", ct);
            return policy.Contains(package, StringComparison.Ordinal) ? $"Device owner déjà en place ({package})." : null;
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains(package, StringComparison.Ordinal))
        {
            // dumpsys a pu contenir « Exception » ou « Error » : son texte est dans le message
            return $"Device owner déjà en place ({package}).";
        }
        catch (InvalidOperationException) { return null; }
    }

    /// <summary>Message d'erreur sans la pile d'appels Java (lignes « at … »).</summary>
    public static string ShortError(string message)
    {
        var lines = message.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("at ")).ToList();
        var ex = lines.FirstOrDefault(l => l.Contains("Exception:"));
        return ex ?? (lines.Count > 0 ? string.Join(" ", lines.Take(2)) : message.Trim());
    }
}
