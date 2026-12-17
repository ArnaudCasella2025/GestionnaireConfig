using GestionnaireConfig.Core.Models;

namespace GestionnaireConfig.Core.Services;

public static class CompatibilityChecker
{
    /// <summary>Retourne la liste des avertissements (vide = tout est compatible).</summary>
    public static List<string> Check(Profile profile, AppSettings settings)
    {
        var warnings = new List<string>();

        // 1. Les versions choisies existent-elles dans les paramètres ?
        foreach (var kind in new[] { ComponentKind.Monitoring, ComponentKind.CheckIn, ComponentKind.Server })
        {
            var v = profile.GetVersion(kind);
            if (string.IsNullOrWhiteSpace(v))
                warnings.Add($"{kind.Label()} : aucune version sélectionnée.");
            else if (settings.GetComponent(kind)!.Find(v) is null)
                warnings.Add($"{kind.Label()} : la version {v} n'existe pas dans les paramètres.");
        }
        if (string.IsNullOrWhiteSpace(profile.Experience))
            warnings.Add("Aucune expérience sélectionnée.");
        else if (string.IsNullOrWhiteSpace(profile.BuildVersion))
            warnings.Add("Build : aucune version sélectionnée.");
        else if (settings.FindBuild(profile.Experience, profile.BuildVersion) is null)
            warnings.Add($"Build : la version {profile.BuildVersion} de {profile.Experience} n'existe pas dans les paramètres.");

        if (!string.IsNullOrWhiteSpace(profile.DaemonVersion))
        {
            if (settings.FindDaemon(profile.DaemonVersion) is null)
                warnings.Add($"Daemon : la version {profile.DaemonVersion} n'existe pas dans les paramètres.");
        }
        else if (settings.Daemons.Count > 0)
            warnings.Add("Daemon : aucune version sélectionnée (le daemon ne sera pas installé).");

        // 2. Règles de compatibilité : règles dont la condition est vraie, puis paliers
        var matching = settings.CompatibilityRules.Where(r => r.Enabled)
            .Where(r => Applies(r.SourceComponent, r.SourceExperience, profile))
            .Where(r => !string.IsNullOrWhiteSpace(profile.GetVersion(r.SourceComponent)))
            .Where(r => VersionComparer.Satisfies(profile.GetVersion(r.SourceComponent), r.SourceOperator, r.SourceVersion))
            .ToList();

        foreach (var rule in KeepMostSpecificTiers(matching))
        {
            var sourceVersion = profile.GetVersion(rule.SourceComponent)!;
            if (!Applies(rule.TargetComponent, rule.TargetExperience, profile)) continue;
            var targetVersion = profile.GetVersion(rule.TargetComponent);
            if (string.IsNullOrWhiteSpace(targetVersion)) continue;
            if (rule.TargetOperator == VersionOperator.Any) continue;
            if (VersionComparer.Satisfies(targetVersion, rule.TargetOperator, rule.TargetVersion)) continue;

            var msg = $"{Describe(rule.SourceComponent, profile)} {sourceVersion} requiert " +
                      $"{Describe(rule.TargetComponent, profile)} {rule.TargetOperator.Symbol()} {rule.TargetVersion} " +
                      $"(sélectionné : {targetVersion}).";
            if (!string.IsNullOrWhiteSpace(rule.Comment)) msg += $" — {rule.Comment}";
            warnings.Add(msg);
        }
        return warnings;
    }

    /// <summary>
    /// Paliers : parmi des règles « SI X ≥ a ALORS Y op v » et « SI X ≥ b ALORS Y op w » (même composant source
    /// et expérience, même composant cible et expérience, même opérateur cible), seul le palier le plus haut
    /// (b si b &gt; a) s'applique. Symétrique pour ≤ / &lt; (le palier le plus bas l'emporte).
    /// Les règles « = », « ≠ » ou « * » s'appliquent toujours.
    /// Ex. : Serveur ≥ 0.4.0-dev1 → Monitoring = 2.0.3 et Serveur ≥ 0.4.0 → Monitoring = 2.0.4 :
    /// pour un serveur 0.4.0, seule la 2e règle compte.
    /// </summary>
    public static IEnumerable<CompatibilityRule> KeepMostSpecificTiers(IEnumerable<CompatibilityRule> matching)
    {
        static int Direction(VersionOperator op) => op switch
        {
            VersionOperator.GreaterOrEqual or VersionOperator.Greater => 1,
            VersionOperator.LessOrEqual or VersionOperator.Less => -1,
            _ => 0
        };
        static string Norm(string s) => s.Trim().ToLowerInvariant();

        var list = matching.ToList();
        foreach (var rule in list)
        {
            var dir = Direction(rule.SourceOperator);
            if (dir == 0) { yield return rule; continue; }
            var superseded = list.Any(other =>
                !ReferenceEquals(other, rule) &&
                Direction(other.SourceOperator) == dir &&
                other.SourceComponent == rule.SourceComponent && Norm(other.SourceExperience) == Norm(rule.SourceExperience) &&
                other.TargetComponent == rule.TargetComponent && Norm(other.TargetExperience) == Norm(rule.TargetExperience) &&
                other.TargetOperator == rule.TargetOperator &&
                dir * VersionComparer.Instance.Compare(other.SourceVersion, rule.SourceVersion) > 0);
            if (!superseded) yield return rule;
        }
    }

    private static bool Applies(ComponentKind kind, string experience, Profile profile) =>
        kind != ComponentKind.Build
        || string.IsNullOrWhiteSpace(experience)
        || string.Equals(experience.Trim(), profile.Experience.Trim(), StringComparison.OrdinalIgnoreCase);

    private static string Describe(ComponentKind kind, Profile profile) =>
        kind == ComponentKind.Build ? $"Build {profile.Experience}" : kind.Label();
}
