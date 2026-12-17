using GestionnaireConfig.Core.Models;

namespace GestionnaireConfig.Core.Services;

/// <summary>
/// Bouton Check : vérifie que ce qui est en place (PC et casques) correspond au profil, sans rien modifier.
/// Erreur (rouge) = non conforme ; avertissement (orange) = à regarder, n'empêche pas Launch.
/// </summary>
public sealed class CheckService
{
    private readonly AppSettings _settings;
    private readonly IAdbClient _adb;

    public CheckService(AppSettings settings, IAdbClient adb)
    {
        _settings = settings;
        _adb = adb;
    }

    /// <summary>Contrôles côté PC : compatibilité, Venue, Configs, versions de Monitoring / Check-in / Serveur.</summary>
    public List<DeployStep> BuildLocalChecks(Profile p) =>
    [
        new("Check : compatibilité des versions", _ =>
        {
            var w = CompatibilityChecker.Check(p, _settings);
            if (w.Count > 0) throw new InvalidOperationException(string.Join("\n", w));
            return Task.FromResult(StepOutcome.Ok("Aucune incompatibilité."));
        }),
        new($"Check : Venue ({p.Device})", _ => Task.FromResult(CheckVenue(p))),
        new("Check : Configs", (report, ct) => Task.FromResult(CheckConfigs(p, ct, report))),
        new("Check : Monitoring", (report, ct) => Task.FromResult(CheckApp(ComponentKind.Monitoring, p.MonitoringVersion, ct, report))),
        new("Check : Check-in", (report, ct) => Task.FromResult(CheckApp(ComponentKind.CheckIn, p.CheckInVersion, ct, report))),
        new("Check : Serveur", (report, ct) => Task.FromResult(CheckApp(ComponentKind.Server, p.ServerVersion, ct, report))),
    ];

    public StepOutcome CheckVenue(Profile p)
    {
        var source = p.VenueSourceFile;
        if (string.IsNullOrWhiteSpace(source)) throw new InvalidOperationException("Aucun fichier Venue dans le profil.");
        if (Directory.Exists(source)) throw new InvalidOperationException($"Le chemin Venue est un dossier, pas un fichier : {source}");
        if (!File.Exists(source)) throw new FileNotFoundException($"Fichier Venue en ligne introuvable : {source}");
        var folder = _settings.GetVenueTarget(p.Device);
        if (string.IsNullOrWhiteSpace(folder)) throw new InvalidOperationException($"Emplacement Venue {p.Device} non configuré dans les paramètres.");
        var name = string.IsNullOrWhiteSpace(_settings.VenueTargetFileName) ? Path.GetFileName(source) : _settings.VenueTargetFileName.Trim();
        var local = Path.Combine(folder, name);
        if (!File.Exists(local)) throw new FileNotFoundException($"Fichier Venue absent en local : {local}");
        if (!FolderComparer.SameContent(source, local))
            throw new InvalidOperationException($"Le fichier local {local} est différent de celui en ligne ({Path.GetFileName(source)}).");
        return StepOutcome.Ok($"Identique : {local}");
    }

    public StepOutcome CheckConfigs(Profile p, CancellationToken ct, Action<string>? report = null)
    {
        if (string.IsNullOrWhiteSpace(p.ConfigSourceFolder)) throw new InvalidOperationException("Aucun dossier Configs dans le profil.");
        if (string.IsNullOrWhiteSpace(_settings.ConfigRoot) || string.IsNullOrWhiteSpace(p.Experience))
            throw new InvalidOperationException("Dossier de config ou expérience non défini.");
        var local = Path.Combine(_settings.ConfigRoot, ProfileStore.SafeFileName(p.Experience));
        // config.global.json : le déploiement remplace PackageVersion par la version de build → on compare à ce contenu attendu
        Func<byte[], byte[]>? Expected(string rel) =>
            !string.IsNullOrWhiteSpace(p.BuildVersion) &&
            string.Equals(Path.GetFileName(rel), ConfigPatcher.GlobalConfigFileName, StringComparison.OrdinalIgnoreCase)
                ? bytes => ConfigPatcher.ExpectedGlobalConfig(bytes, p.BuildVersion)
                : null;
        var c = FolderComparer.Compare(p.ConfigSourceFolder, local, byContent: true, Expected, ct, report);
        var msg = c.Summary("fichier(s)") + $" ({local})";
        if (!c.IsIdentical) throw new InvalidOperationException(msg);
        return c.Extra.Count > 0 ? StepOutcome.Warn(msg) : StepOutcome.Ok(msg);
    }

    /// <summary>
    /// Version installée = contenu du dossier local identique à celui de la version du profil sur le drive
    /// (taille + date de chaque fichier ; les exécutables Unity ne portent pas le numéro de version de l'app).
    /// </summary>
    public StepOutcome CheckApp(ComponentKind kind, string version, CancellationToken ct, Action<string>? report = null)
    {
        var comp = _settings.GetComponent(kind)!;
        if (string.IsNullOrWhiteSpace(version)) throw new InvalidOperationException("Aucune version choisie dans le profil.");
        var v = comp.Find(version) ?? throw new InvalidOperationException($"Version {version} absente des paramètres.");
        if (string.IsNullOrWhiteSpace(comp.TargetFolder)) throw new InvalidOperationException("Dossier local non configuré.");
        if (!Directory.Exists(comp.TargetFolder)) throw new DirectoryNotFoundException($"Dossier local absent : {comp.TargetFolder}");
        var c = FolderComparer.Compare(v.DriveFolder, comp.TargetFolder, byContent: false, null, ct, report);
        if (!c.IsIdentical)
            throw new InvalidOperationException($"Le dossier local ne correspond pas à la version {v.Version} : " + c.Summary("fichier(s)"));
        if (!string.IsNullOrWhiteSpace(v.ExeName) && !File.Exists(Path.Combine(comp.TargetFolder, v.ExeName)))
            throw new FileNotFoundException($"{v.ExeName} introuvable dans {comp.TargetFolder}");
        var msg = $"Version {v.Version} en place ({c.Compared} fichier(s) conformes)";
        return c.Extra.Count > 0 ? StepOutcome.Warn(msg + " — " + c.Summary("fichier(s)").Split(" — ").Last()) : StepOutcome.Ok(msg);
    }

    /// <summary>Contrôles des casques connectés : version du build et du daemon installés, comparées aux APK du profil.</summary>
    public async Task<List<DeployStep>> BuildHeadsetChecksAsync(Profile p, CancellationToken ct)
    {
        IReadOnlyList<AdbDevice> devices;
        try { devices = await _adb.GetDevicesAsync(ct); }
        catch (Exception ex) { return [DeployStep.Done("Check : casques", StepStatus.Error, ex.Message)]; }
        if (devices.Count == 0)
            return [DeployStep.Done("Check : casques", StepStatus.Warning, "Aucun casque connecté : versions des casques non vérifiées.")];

        var expected = new List<(string What, Func<ApkInfo> Read)>
        {
            ($"build {p.Experience} {p.BuildVersion}", () =>
            {
                var b = _settings.FindBuild(p.Experience, p.BuildVersion) ?? throw new InvalidOperationException($"Build {p.BuildVersion} de {p.Experience} absent des paramètres.");
                return ApkReader.ReadInfo(b.ApkPath);
            }),
        };
        if (!string.IsNullOrWhiteSpace(p.DaemonVersion))
            expected.Add(($"daemon {p.DaemonVersion}", () =>
            {
                var d = _settings.FindDaemon(p.DaemonVersion) ?? throw new InvalidOperationException($"Daemon {p.DaemonVersion} absent des paramètres.");
                return ApkReader.ReadInfo(d.ApkPath);
            }));

        // Lecture des APK attendus une seule fois (sur le drive)
        var infos = new Dictionary<string, Lazy<ApkInfo>>();
        foreach (var (what, read) in expected) infos[what] = new Lazy<ApkInfo>(read, LazyThreadSafetyMode.ExecutionAndPublication);

        var steps = new List<DeployStep>();
        foreach (var d in devices)
        {
            var label = string.IsNullOrWhiteSpace(d.Model) ? d.Serial : $"{d.Model} [{d.Serial}]";
            if (!d.IsReady)
            {
                steps.Add(DeployStep.Done($"Check : casque {label}", StepStatus.Warning, $"{d.StateLabel} : non vérifié."));
                continue;
            }
            foreach (var (what, _) in expected)
            {
                steps.Add(new DeployStep($"Check : casque {label} — {what}", async ct2 =>
                {
                    ApkInfo apk;
                    try { apk = infos[what].Value; }
                    catch (Exception ex) { throw new InvalidOperationException("APK attendu illisible : " + ex.Message); }
                    var installed = await _adb.GetInstalledAppAsync(d.Serial, apk.Package, ct2)
                                    ?? throw new InvalidOperationException($"{apk.Package} n'est pas installé (attendu : {apk.VersionLabel}).");
                    var codeOk = apk.VersionCode is null || installed.VersionCode == apk.VersionCode;
                    var nameOk = apk.VersionName is null || installed.VersionName == apk.VersionName;
                    if (!codeOk || !nameOk)
                        throw new InvalidOperationException($"Installé : {installed.Label} — attendu : {apk.VersionLabel} ({apk.Package}).");
                    if (apk.VersionCode is null && apk.VersionName is null)
                        return StepOutcome.Warn($"Installé : {installed.Label} — version de l'APK attendu illisible, comparaison impossible.");
                    return StepOutcome.Ok($"{installed.Label} conforme ({apk.Package}).");
                }));
            }
        }
        return steps;
    }
}
