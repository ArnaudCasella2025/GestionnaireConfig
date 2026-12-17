using GestionnaireConfig.Core.Models;
using GestionnaireConfig.Core.Services;

namespace GestionnaireConfig.Core.Tests;

public class CheckTests
{
    private sealed class Env : IDisposable
    {
        public readonly TempDir T = new();
        public readonly AppSettings S = new();
        public readonly FakeAdb Adb = new();
        public readonly Profile P;

        public Env()
        {
            S.VenueTargetPico = T.Sub("venue-pico");
            S.ConfigRoot = T.Sub("configs");
            S.Monitoring.TargetFolder = T.Sub("local", "monitoring");
            S.CheckIn.TargetFolder = T.Sub("local", "checkin");
            S.Server.TargetFolder = T.Sub("local", "server");
            T.File("drive/mon/2.1/Monitoring.exe", "mon"); T.File("drive/mon/2.1/data/x.dat", "data");
            T.File("drive/chk/1.0/CheckIn.exe", "chk");
            T.File("drive/srv/3.0/Server.exe", "srv");
            S.Monitoring.Versions.Add(new AppVersion { Version = "2.1", DriveFolder = T.Sub("drive", "mon", "2.1"), ExeName = "Monitoring.exe" });
            S.CheckIn.Versions.Add(new AppVersion { Version = "1.0", DriveFolder = T.Sub("drive", "chk", "1.0"), ExeName = "CheckIn.exe" });
            S.Server.Versions.Add(new AppVersion { Version = "3.0", DriveFolder = T.Sub("drive", "srv", "3.0"), ExeName = "Server.exe" });
            Directory.CreateDirectory(T.Sub("drive", "apk"));
            AxmlBuilder.WriteApk(T.Sub("drive", "apk", "space.apk"), "com.studio.space", 128, "0.8.28");
            AxmlBuilder.WriteApk(T.Sub("drive", "apk", "daemon.apk"), "com.LucidRealities.Daemon", 12, "1.2");
            S.Builds.Add(new BuildVersion { Experience = "Space", Version = "0.8.28", DriveFolder = T.Sub("drive", "apk"), ApkName = "space.apk" });
            S.Daemons.Add(new BuildVersion { Version = "1.2", DriveFolder = T.Sub("drive", "apk"), ApkName = "daemon.apk" });
            T.File("sources/cfg/game.ini", "ini");
            T.File("sources/cfg/config.global.json", "{\n    \"ID\": \"Space\",\n    \"PackageVersion\": \"0.8.27\"\n}");
            P = new Profile
            {
                Name = "Salle", Experience = "Space", Device = DeviceType.PICO,
                VenueSourceFile = T.File("sources/RoomSetup.json", "{room}"),
                ConfigSourceFolder = T.Sub("sources", "cfg"),
                MonitoringVersion = "2.1", CheckInVersion = "1.0", ServerVersion = "3.0", BuildVersion = "0.8.28", DaemonVersion = "1.2"
            };
        }

        public CheckService Check => new(S, Adb);

        /// <summary>Déploiement réel des fichiers PC (sert de référence « tout est conforme »).</summary>
        public async Task DeployPc()
        {
            foreach (var step in new DeployService(S, Adb).BuildFileSteps(P))
                Assert.True(await step.RunAsync(default), step.Title + " : " + step.Message);
        }

        public void Dispose() => T.Dispose();
    }

    private static async Task<List<DeployStep>> Run(IEnumerable<DeployStep> steps)
    {
        var list = steps.ToList();
        foreach (var s in list) if (s.Execute is not null) await s.RunAsync(default);
        return list;
    }

    [Fact]
    public async Task AfterDeploy_AllLocalChecksPass()
    {
        using var e = new Env();
        await e.DeployPc();
        var steps = await Run(e.Check.BuildLocalChecks(e.P));
        Assert.All(steps, s => Assert.True(s.Status == StepStatus.Success, $"{s.Title} : {s.Status} {s.Message}"));
    }

    [Fact]
    public async Task Venue_LocalDifferent_IsError()
    {
        using var e = new Env();
        await e.DeployPc();
        File.WriteAllText(Path.Combine(e.S.VenueTargetPico, "RoomSetup.json"), "{autre}");
        var r = Assert.Throws<InvalidOperationException>(() => e.Check.CheckVenue(e.P));
        Assert.Contains("différent", r.Message);
    }

    [Fact]
    public async Task Configs_GlobalConfigWithPatchedVersion_IsConsideredIdentical_ButOtherChangeIsNot()
    {
        using var e = new Env();
        await e.DeployPc();
        Assert.Equal(StepStatus.Success, e.Check.CheckConfigs(e.P, default).Status);

        // PackageVersion local ≠ build du profil → différent
        e.P.BuildVersion = "0.8.29";
        Assert.Throws<InvalidOperationException>(() => e.Check.CheckConfigs(e.P, default));
        e.P.BuildVersion = "0.8.28";

        // fichier source modifié en ligne → différent ; fichier en plus en local → simple avertissement
        File.WriteAllText(Path.Combine(e.P.ConfigSourceFolder, "game.ini"), "ini v2");
        var ex = Assert.Throws<InvalidOperationException>(() => e.Check.CheckConfigs(e.P, default));
        Assert.Contains("game.ini", ex.Message);
        File.WriteAllText(Path.Combine(e.P.ConfigSourceFolder, "game.ini"), "ini");
        File.SetLastWriteTimeUtc(Path.Combine(e.P.ConfigSourceFolder, "game.ini"), DateTime.UtcNow);
        File.WriteAllText(Path.Combine(e.S.ConfigRoot, "Space", "local-only.txt"), "x");
        var r = e.Check.CheckConfigs(e.P, default);
        Assert.Equal(StepStatus.Warning, r.Status);
        Assert.Contains("local-only.txt", r.Message);
    }

    [Fact]
    public async Task App_OtherVersionInPlace_IsError()
    {
        using var e = new Env();
        await e.DeployPc();
        Assert.Equal(StepStatus.Success, e.Check.CheckApp(ComponentKind.Server, "3.0", default).Status);

        T2(e, "drive/srv/3.1/Server.exe", "srv 3.1");
        e.S.Server.Versions.Add(new AppVersion { Version = "3.1", DriveFolder = e.T.Sub("drive", "srv", "3.1"), ExeName = "Server.exe" });
        var ex = Assert.Throws<InvalidOperationException>(() => e.Check.CheckApp(ComponentKind.Server, "3.1", default));
        Assert.Contains("ne correspond pas à la version 3.1", ex.Message);
        Assert.Contains("Server.exe", ex.Message);
    }

    private static void T2(Env e, string rel, string content)
    {
        e.T.File(rel, content);
        File.SetLastWriteTimeUtc(e.T.Sub(rel.Split('/')), DateTime.UtcNow.AddDays(1));
    }

    [Fact]
    public async Task App_NeverDeployed_IsError()
    {
        using var e = new Env();
        var steps = await Run(e.Check.BuildLocalChecks(e.P));
        Assert.All(steps.Skip(1), s => Assert.Equal(StepStatus.Error, s.Status));
    }

    [Fact]
    public async Task Headsets_VersionsComparedWithApks()
    {
        using var e = new Env();
        e.Adb.Devices.Add(new AdbDevice("A", "device", "Pico 4", ""));
        e.Adb.Devices.Add(new AdbDevice("B", "device", "Pico 4", ""));
        e.Adb.Devices.Add(new AdbDevice("C", "unauthorized", "", ""));
        e.Adb.Versions["A/com.studio.space"] = new InstalledApp("0.8.28", 128);
        e.Adb.Versions["A/com.LucidRealities.Daemon"] = new InstalledApp("1.2", 12);
        e.Adb.Versions["B/com.studio.space"] = new InstalledApp("0.8.27", 127);
        var steps = await Run(await e.Check.BuildHeadsetChecksAsync(e.P, default));
        string Status(string title) => string.Join(",", steps.Where(s => s.Title.Contains(title)).Select(s => s.Status));
        Assert.Equal("Success,Success", Status("[A]"));
        Assert.Equal("Error,Error", Status("[B]"));        // build trop ancien + daemon absent
        Assert.Contains("attendu : 0.8.28 (code 128)", steps.First(s => s.Title.Contains("[B]")).Message);
        Assert.Equal("Warning", Status("casque C"));
    }

    [Fact]
    public async Task Headsets_NoneConnected_IsWarning()
    {
        using var e = new Env();
        var s = Assert.Single(await e.Check.BuildHeadsetChecksAsync(e.P, default));
        Assert.Equal(StepStatus.Warning, s.Status);
    }

    [Fact]
    public void ApkReader_ReadsVersion()
    {
        using var e = new Env();
        var info = ApkReader.ReadInfo(e.T.Sub("drive", "apk", "space.apk"));
        Assert.Equal(("com.studio.space", "0.8.28", 128L), (info.Package, info.VersionName, info.VersionCode));
    }

    [Fact]
    public void ParseDumpsys()
    {
        const string output = "Packages:\n  Package [com.studio.space] (a1b2c3):\n    userId=10123\n    versionCode=128 minSdk=29 targetSdk=32\n    versionName=0.8.28\n";
        var v = AdbClient.ParseDumpsysVersion(output);
        Assert.Equal(("0.8.28", 128L), (v.VersionName, v.VersionCode));
    }
}
