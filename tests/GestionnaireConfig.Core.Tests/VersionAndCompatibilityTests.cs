using GestionnaireConfig.Core.Models;
using GestionnaireConfig.Core.Services;

namespace GestionnaireConfig.Core.Tests;

public class VersionComparerTests
{
    [Theory]
    [InlineData("1.10", "1.9", 1)]
    [InlineData("1.2", "1.2.0", 0)]
    [InlineData("v2.0", "2.0", 0)]
    [InlineData("1.0.0", "1.0.0-rc1", 1)]
    [InlineData("1.0.0-rc1", "1.0.0-rc2", -1)]
    [InlineData("3.0.1", "3.1", -1)]
    public void Compare(string a, string b, int expected) =>
        Assert.Equal(expected, Math.Sign(VersionComparer.Instance.Compare(a, b)));

    [Theory]
    [InlineData("3.0", VersionOperator.GreaterOrEqual, "3.0", true)]
    [InlineData("2.9", VersionOperator.GreaterOrEqual, "3.0", false)]
    [InlineData("4.2", VersionOperator.LessOrEqual, "4.2", true)]
    [InlineData("4.3", VersionOperator.LessOrEqual, "4.2", false)]
    [InlineData("1.0", VersionOperator.Any, "", true)]
    [InlineData("1.0", VersionOperator.NotEqual, "1.0.0", false)]
    public void Satisfies(string v, VersionOperator op, string r, bool expected) =>
        Assert.Equal(expected, VersionComparer.Satisfies(v, op, r));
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
}
