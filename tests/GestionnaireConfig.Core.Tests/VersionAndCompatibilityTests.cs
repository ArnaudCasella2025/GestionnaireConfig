using GestionnaireConfig.Core.Models;
using GestionnaireConfig.Core.Services;

namespace GestionnaireConfig.Core.Tests;

public class VersionComparerTests
{
    [Theory]
    [InlineData("1.10", "1.9", 1)]
    [InlineData("1.2", "1.2.0", 0)]
    [InlineData("v2.0", "2.0", 0)]
    [InlineData("3.0.1", "3.1", -1)]
    // Notation maison : dev < alpha < beta < rc < release (version nue) < f (fix)
    [InlineData("0.3.9", "0.3.8", 1)]
    [InlineData("0.3.10", "0.3.9", 1)]
    [InlineData("0.4.0-dev1", "0.4.0", -1)]
    [InlineData("0.4.0-dev1", "0.4.0-rc1", -1)]
    [InlineData("0.4.0-rc1", "0.4.0", -1)]
    [InlineData("0.4.0f1", "0.4.0", 1)]
    [InlineData("0.4.0f1", "0.4.0-rc1", 1)]
    [InlineData("0.4.0f2", "0.4.0f1", 1)]
    [InlineData("0.4.0f9", "0.4.1-dev1", -1)]
    [InlineData("0.4.0-dev1", "0.4.0-dev2", -1)]
    [InlineData("0.4.0-dev10", "0.4.0-dev9", 1)]
    [InlineData("0.4.0-dev", "0.4.0-dev1", -1)]
    [InlineData("0.4.0-alpha2", "0.4.0-beta1", -1)]
    [InlineData("0.4.0-beta1", "0.4.0-rc1", -1)]
    [InlineData("0.4.0-rc1", "0.4.1", -1)]
    [InlineData("0.4.0f1", "0.4.1", -1)]
    [InlineData("0.4", "0.4.0", 0)]
    [InlineData("0.4.0-DEV1", "0.4.0-dev1", 0)]
    [InlineData("0.4.0-f1", "0.4.0f1", 0)]
    [InlineData("0.4.0.rc1", "0.4.0-rc1", 0)]
    [InlineData("v0.4.0f1", "0.4.0f1", 0)]
    public void Compare(string a, string b, int expected) =>
        Assert.Equal(expected, Math.Sign(VersionComparer.Instance.Compare(a, b)));

    [Theory]
    [InlineData("3.0", VersionOperator.GreaterOrEqual, "3.0", true)]
    [InlineData("2.9", VersionOperator.GreaterOrEqual, "3.0", false)]
    [InlineData("4.2", VersionOperator.LessOrEqual, "4.2", true)]
    [InlineData("4.3", VersionOperator.LessOrEqual, "4.2", false)]
    [InlineData("1.0", VersionOperator.Any, "", true)]
    [InlineData("1.0", VersionOperator.NotEqual, "1.0.0", false)]
    [InlineData("0.4.0-dev3", VersionOperator.GreaterOrEqual, "0.4.0", false)]
    [InlineData("0.4.0f1", VersionOperator.LessOrEqual, "0.4.0", false)]
    [InlineData("0.4.0f1", VersionOperator.Greater, "0.4.0", true)]
    public void Satisfies(string v, VersionOperator op, string r, bool expected) =>
        Assert.Equal(expected, VersionComparer.Satisfies(v, op, r));

    [Fact]
    public void Sort_HouseNotation()
    {
        var list = new List<string> { "0.4.0-rc1", "0.4.1", "0.4.0f1", "0.3.9", "0.4.0", "0.4.0-dev1", "0.3.10" };
        list.Sort(VersionComparer.Instance);
        Assert.Equal(["0.3.9", "0.3.10", "0.4.0-dev1", "0.4.0-rc1", "0.4.0", "0.4.0f1", "0.4.1"], list);
    }

    [Fact]
    public void Rule_MaximumServer_WithSuffixes()
    {
        // Serveur ≤ 0.4.0 : 0.4.0-dev1 et -rc1 sont AVANT 0.4.0 (acceptés), 0.4.0f1 est APRÈS (refusé)
        Assert.True(VersionComparer.Satisfies("0.4.0-dev1", VersionOperator.LessOrEqual, "0.4.0"));
        Assert.True(VersionComparer.Satisfies("0.4.0-rc1", VersionOperator.LessOrEqual, "0.4.0"));
        Assert.False(VersionComparer.Satisfies("0.4.0f1", VersionOperator.LessOrEqual, "0.4.0"));
        // Serveur ≥ 0.4.0 : un fix l'accepte, une dev non
        Assert.True(VersionComparer.Satisfies("0.4.0f1", VersionOperator.GreaterOrEqual, "0.4.0"));
        Assert.False(VersionComparer.Satisfies("0.4.0-dev3", VersionOperator.GreaterOrEqual, "0.4.0"));
    }
}

public class CompatibilityCheckerTests
{
    private static AppSettings Settings()
    {
        var s = new AppSettings();
        s.Experiences.Add(new ExperienceDefinition { Name = "Space" });
        s.Experiences.Add(new ExperienceDefinition { Name = "Jungle" });
        foreach (var v in new[] { "2.0", "2.1" }) s.Monitoring.Versions.Add(new AppVersion { Version = v });
        s.CheckIn.Versions.Add(new AppVersion { Version = "1.0" });
        foreach (var v in new[] { "2.5", "3.0", "4.3" }) s.Server.Versions.Add(new AppVersion { Version = v });
        s.Builds.Add(new BuildVersion { Experience = "Space", Version = "1.5" });
        s.Builds.Add(new BuildVersion { Experience = "Jungle", Version = "1.5" });
        // Monitoring 2.1 -> Serveur >= 3.0
        s.CompatibilityRules.Add(new CompatibilityRule
        {
            SourceComponent = ComponentKind.Monitoring, SourceOperator = VersionOperator.Equal, SourceVersion = "2.1",
            TargetComponent = ComponentKind.Server, TargetOperator = VersionOperator.GreaterOrEqual, TargetVersion = "3.0"
        });
        // Build Space >= 1.5 -> Serveur <= 4.2
        s.CompatibilityRules.Add(new CompatibilityRule
        {
            SourceComponent = ComponentKind.Build, SourceExperience = "Space", SourceOperator = VersionOperator.GreaterOrEqual, SourceVersion = "1.5",
            TargetComponent = ComponentKind.Server, TargetOperator = VersionOperator.LessOrEqual, TargetVersion = "4.2", Comment = "API v4"
        });
        return s;
    }

    private static Profile P(string exp, string mon, string srv) => new()
    {
        Experience = exp, MonitoringVersion = mon, CheckInVersion = "1.0", ServerVersion = srv, BuildVersion = "1.5"
    };

    [Fact]
    public void Compatible_NoWarning() => Assert.Empty(CompatibilityChecker.Check(P("Space", "2.1", "3.0"), Settings()));

    [Fact]
    public void Daemon_RuleAndExistence()
    {
        var s = Settings();
        s.Daemons.Add(new BuildVersion { Version = "1.2" });
        s.CompatibilityRules.Add(new CompatibilityRule
        {
            SourceComponent = ComponentKind.Server, SourceOperator = VersionOperator.GreaterOrEqual, SourceVersion = "3.0",
            TargetComponent = ComponentKind.Daemon, TargetOperator = VersionOperator.GreaterOrEqual, TargetVersion = "1.3"
        });
        var p = P("Space", "2.1", "3.0");
        Assert.Contains("Daemon : aucune version sélectionnée", Assert.Single(CompatibilityChecker.Check(p, s)));
        p.DaemonVersion = "1.2";
        Assert.Contains("Serveur 3.0 requiert Daemon ≥ 1.3", Assert.Single(CompatibilityChecker.Check(p, s)));
        p.DaemonVersion = "9.9";
        Assert.Contains(CompatibilityChecker.Check(p, s), w => w.Contains("9.9 n'existe pas"));
    }

    [Fact]
    public void MinimumServerVersion_Warns()
    {
        var w = Assert.Single(CompatibilityChecker.Check(P("Space", "2.1", "2.5"), Settings()));
        Assert.Contains("Monitoring 2.1 requiert Serveur ≥ 3.0", w);
    }

    [Fact]
    public void RuleNotTriggered_WhenSourceDoesNotMatch() =>
        Assert.Empty(CompatibilityChecker.Check(P("Space", "2.0", "2.5"), Settings()));

    [Fact]
    public void MaximumServerVersion_ForExperienceBuild()
    {
        var w = Assert.Single(CompatibilityChecker.Check(P("Space", "2.0", "4.3"), Settings()));
        Assert.Contains("Build Space 1.5 requiert Serveur ≤ 4.2", w);
        Assert.Contains("API v4", w);
    }

    [Fact]
    public void BuildRule_IgnoredForOtherExperience() =>
        Assert.Empty(CompatibilityChecker.Check(P("Jungle", "2.0", "4.3"), Settings()));

    [Fact]
    public void DisabledRule_Ignored()
    {
        var s = Settings();
        foreach (var r in s.CompatibilityRules) r.Enabled = false;
        Assert.Empty(CompatibilityChecker.Check(P("Space", "2.1", "4.3"), s));
    }

    [Fact]
    public void UnknownOrMissingVersions_Warn()
    {
        var p = P("Space", "9.9", "3.0");
        p.CheckInVersion = "";
        p.BuildVersion = "7.0";
        var w = CompatibilityChecker.Check(p, Settings());
        Assert.Contains(w, x => x.Contains("Monitoring") && x.Contains("9.9"));
        Assert.Contains(w, x => x.Contains("Check-in") && x.Contains("aucune version"));
        Assert.Contains(w, x => x.Contains("Build") && x.Contains("7.0"));
    }

    // ---- Paliers (cas réel : Serveur ≥ 0.4.0-dev1 → Monitoring 2.0.3 ; Serveur ≥ 0.4.0 → Monitoring 2.0.4) ----
    private static AppSettings Tiers()
    {
        var s = new AppSettings();
        foreach (var v in new[] { "2.0.3", "2.0.4" }) s.Monitoring.Versions.Add(new AppVersion { Version = v });
        s.CheckIn.Versions.Add(new AppVersion { Version = "2.0.4" });
        foreach (var v in new[] { "0.4.0-dev1", "0.4.0-dev2", "0.4.0", "0.4.0f1" }) s.Server.Versions.Add(new AppVersion { Version = v });
        s.Builds.Add(new BuildVersion { Experience = "Darwin", Version = "0.8.27" });
        CompatibilityRule R(string from, string mon) => new()
        {
            SourceComponent = ComponentKind.Server, SourceOperator = VersionOperator.GreaterOrEqual, SourceVersion = from,
            TargetComponent = ComponentKind.Monitoring, TargetOperator = VersionOperator.Equal, TargetVersion = mon
        };
        s.CompatibilityRules.Add(R("0.4.0", "2.0.4"));
        s.CompatibilityRules.Add(R("0.4.0-dev1", "2.0.3"));
        return s;
    }

    private static Profile TP(string server, string monitoring) => new()
    {
        Experience = "Darwin", BuildVersion = "0.8.27", CheckInVersion = "2.0.4", ServerVersion = server, MonitoringVersion = monitoring
    };

    [Theory]
    [InlineData("0.4.0", "2.0.4", true)]
    [InlineData("0.4.0f1", "2.0.4", true)]
    [InlineData("0.4.0", "2.0.3", false)]
    [InlineData("0.4.0-dev2", "2.0.3", true)]
    [InlineData("0.4.0-dev1", "2.0.3", true)]
    [InlineData("0.4.0-dev2", "2.0.4", false)]
    public void Tiers_HighestThresholdWins(string server, string monitoring, bool compatible)
    {
        var w = CompatibilityChecker.Check(TP(server, monitoring), Tiers());
        Assert.Equal(compatible, w.Count == 0);
        if (!compatible) Assert.Single(w);
    }

    [Fact]
    public void Tiers_DifferentTargetOperators_BothApply()
    {
        // SI Serveur ≥ 0.4.0-dev1 ALORS Monitoring ≥ 2.0.3  et  SI Serveur ≥ 0.4.0 ALORS Monitoring ≤ 2.0.4 : deux contraintes distinctes
        var s = Tiers();
        s.CompatibilityRules[0].TargetOperator = VersionOperator.LessOrEqual;
        s.CompatibilityRules[1].TargetOperator = VersionOperator.GreaterOrEqual;
        s.Monitoring.Versions.Add(new AppVersion { Version = "2.0.2" });
        var w = CompatibilityChecker.Check(TP("0.4.0", "2.0.2"), s);
        Assert.Contains(w, x => x.Contains("≥ 2.0.3"));
    }
}
