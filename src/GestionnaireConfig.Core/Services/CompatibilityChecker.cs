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

        // 2. Règles de compatibilité
        foreach (var rule in settings.CompatibilityRules.Where(r => r.Enabled))
        {
            if (!Applies(rule.SourceComponent, rule.SourceExperience, profile)) continue;
            var sourceVersion = profile.GetVersion(rule.SourceComponent);
            if (string.IsNullOrWhiteSpace(sourceVersion)) continue;
            if (!VersionComparer.Satisfies(sourceVersion, rule.SourceOperator, rule.SourceVersion)) continue;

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

    private static bool Applies(ComponentKind kind, string experience, Profile profile) =>
        kind != ComponentKind.Build
        || string.IsNullOrWhiteSpace(experience)
        || string.Equals(experience.Trim(), profile.Experience.Trim(), StringComparison.OrdinalIgnoreCase);

    private static string Describe(ComponentKind kind, Profile profile) =>
        kind == ComponentKind.Build ? $"Build {profile.Experience}" : kind.Label();
}
