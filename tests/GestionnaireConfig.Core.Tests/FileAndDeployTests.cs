using GestionnaireConfig.Core.Models;
using GestionnaireConfig.Core.Services;

namespace GestionnaireConfig.Core.Tests;

public class FileOperationsTests
{
    // Uniquement la vérification (non destructive) : on n'appelle jamais ClearDirectory sur un vrai dossier sensible.
    [Fact]
    public void EnsureSafeToClear_RefusesDangerousPaths()
    {
        Assert.Throws<InvalidOperationException>(() => FileOperations.EnsureSafeToClear(""));
        Assert.Throws<InvalidOperationException>(() => FileOperations.EnsureSafeToClear("relative/path"));
        Assert.Throws<InvalidOperationException>(() => FileOperations.EnsureSafeToClear(Path.GetPathRoot(Path.GetTempPath())!));
        Assert.Throws<InvalidOperationException>(() =>
            FileOperations.EnsureSafeToClear(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
    }

    [Fact]
    public void CopyFileToFolder_FolderInsteadOfFile_GivesClearMessage()
    {
        using var t = new TempDir();
        var ex = Assert.Throws<InvalidOperationException>(() => FileOperations.CopyFileToFolder(Directory.CreateDirectory(t.Sub("Venue")).FullName, t.Sub("dest")));
        Assert.Contains("dossier, pas un fichier", ex.Message);
    }

    [Fact]
    public void EnsureSafeToClear_AcceptsNormalFolder()
    {
        using var t = new TempDir();
        FileOperations.EnsureSafeToClear(t.Sub("app"));
    }

    [Fact]
    public void ClearDirectory_KeepsFolder_RemovesContent()
    {
        using var t = new TempDir();
        t.File("app/a.txt"); t.File("app/sub/deep/b.txt");
        FileOperations.ClearDirectory(t.Sub("app"));
        Assert.True(Directory.Exists(t.Sub("app")));
        Assert.Empty(Directory.EnumerateFileSystemEntries(t.Sub("app")));
    }

    [Fact]
    public void CopyDirectoryContents_Recursive_Overwrites()
    {
        using var t = new TempDir();
        t.File("src/a.txt", "new"); t.File("src/sub/b.txt", "b");
        t.File("dst/a.txt", "old"); t.File("dst/keep.txt", "k");
        Assert.Equal(2, FileOperations.CopyDirectoryContents(t.Sub("src"), t.Sub("dst")));
        Assert.Equal("new", File.ReadAllText(t.Sub("dst", "a.txt")));
        Assert.Equal("b", File.ReadAllText(t.Sub("dst", "sub", "b.txt")));
        Assert.True(File.Exists(t.Sub("dst", "keep.txt")));
    }

    [Fact]
    public void CopyDirectoryContents_ReportsProgress_UpTo100()
    {
        using var t = new TempDir();
        t.File("src/a.txt", new string('a', 3000)); t.File("src/sub/b.bin", new string('b', 5000));
        var msgs = new List<string>();
        Assert.Equal(2, FileOperations.CopyDirectoryContents(t.Sub("src"), t.Sub("dst"), default, msgs.Add));
        Assert.Contains(msgs, m => m.StartsWith("Analyse"));
        Assert.Equal("Copie 100 % — 2/2 fichier(s)", msgs[^1][..msgs[^1].IndexOf(", ")]);
        Assert.Equal(new string('b', 5000), File.ReadAllText(t.Sub("dst", "sub", "b.bin")));
    }

    [Fact]
    public async Task DeployStep_Report_UpdatesMessageWhileRunning()
    {
        var seen = new List<string>();
        var step = new DeployStep("x", async (report, ct) => { report("Copie 100 % — fini"); seen.Add("ok"); await Task.Yield(); return StepOutcome.Ok("terminé"); });
        step.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(DeployStep.Message)) lock (seen) seen.Add(step.Message); };
        Assert.True(await step.RunAsync(default));
        Assert.Contains("Copie 100 % — fini", seen);
        Assert.Equal("terminé", step.Message);
    }

    [Fact]
    public void CopyDirectoryContents_RefusesTargetInsideSource()
    {
        using var t = new TempDir();
        t.File("src/a.txt");
        Assert.Throws<InvalidOperationException>(() => FileOperations.CopyDirectoryContents(t.Sub("src"), t.Sub("src", "inner")));
    }
}

public class DeployServiceTests
{
    private sealed class Env : IDisposable
    {
        public readonly TempDir T = new();
        public readonly AppSettings S = new();
        public readonly Profile P;
        public readonly FakeAdb Adb = new();
        public const string GlobalJson = "{\n  // réglages\n  \"Server\": { \"Port\": 7777 },\n  \"PackageVersion\": \"0.0.1\",\n  \"Name\": \"Space\"\n}\n";

        public Env()
        {
            S.VenueTargetHtc = T.Sub("venue-htc");
            S.VenueTargetPico = T.Sub("venue-pico");
            S.ConfigRoot = T.Sub("configs");
            S.Monitoring.TargetFolder = T.Sub("local", "monitoring");
            S.CheckIn.TargetFolder = T.Sub("local", "checkin");
            S.Server.TargetFolder = T.Sub("local", "server");
            T.File("drive/mon/2.1/Monitoring.exe"); T.File("drive/mon/2.1/data/x.dat");
            T.File("drive/chk/1.0/CheckIn.exe");
            T.File("drive/srv/3.0/Server.exe");
            S.Monitoring.Versions.Add(new AppVersion { Version = "2.1", DriveFolder = T.Sub("drive", "mon", "2.1"), ExeName = "Monitoring.exe" });
            S.CheckIn.Versions.Add(new AppVersion { Version = "1.0", DriveFolder = T.Sub("drive", "chk", "1.0"), ExeName = "CheckIn.exe" });
            S.Server.Versions.Add(new AppVersion { Version = "3.0", DriveFolder = T.Sub("drive", "srv", "3.0"), ExeName = "Server.exe" });
            Directory.CreateDirectory(T.Sub("drive", "apk"));
            AxmlBuilder.WriteApk(T.Sub("drive", "apk", "space-1.5.apk"), "com.studio.space");
            S.Builds.Add(new BuildVersion { Experience = "Space", Version = "1.5", DriveFolder = T.Sub("drive", "apk"), ApkName = "space-1.5.apk" });
            AxmlBuilder.WriteApk(T.Sub("drive", "apk", "daemon-1.2.apk"), "com.LucidRealities.Daemon");
            S.Daemons.Add(new BuildVersion { Version = "1.2", DriveFolder = T.Sub("drive", "apk"), ApkName = "daemon-1.2.apk" });
            T.File("sources/cfg/game.ini", "ini"); T.File("sources/cfg/levels/l1.json", "l1");
            T.File("sources/cfg/config.global.json", GlobalJson);
            P = new Profile
            {
                Name = "Salle A", Experience = "Space", Device = DeviceType.PICO,
                VenueSourceFile = T.File("sources/venue-paris.json", "{venue}"),
                ConfigSourceFolder = T.Sub("sources", "cfg"),
                MonitoringVersion = "2.1", CheckInVersion = "1.0", ServerVersion = "3.0", BuildVersion = "1.5"
            };
        }
        public void Dispose() => T.Dispose();
    }

    [Fact]
    public async Task FileSteps_AllSucceed_AndFilesLandAtTargets()
    {
        using var e = new Env();
        e.T.File("local/monitoring/old-version.dll");
        var svc = new DeployService(e.S, e.Adb);
        foreach (var step in svc.BuildFileSteps(e.P))
            Assert.True(await step.RunAsync(default), $"{step.Title} : {step.Message}");

        Assert.Equal("{venue}", File.ReadAllText(Path.Combine(e.S.VenueTargetPico, "venue-paris.json")));
        Assert.False(Directory.Exists(e.S.VenueTargetHtc));
        Assert.True(File.Exists(Path.Combine(e.S.ConfigRoot, "Space", "levels", "l1.json")));
        Assert.True(File.Exists(Path.Combine(e.S.Monitoring.TargetFolder, "data", "x.dat")));
        Assert.False(File.Exists(Path.Combine(e.S.Monitoring.TargetFolder, "old-version.dll")));
        Assert.True(File.Exists(Path.Combine(e.S.Server.TargetFolder, "Server.exe")));
    }

    [Theory]
    [InlineData(DeployStage.All, 5)]
    [InlineData(DeployStage.Venue, 1)]
    [InlineData(DeployStage.Server, 1)]
    [InlineData(DeployStage.Compatibility, 0)]
    [InlineData(DeployStage.Headsets, 0)]
    public void FileSteps_FilteredByStage(DeployStage stage, int expected)
    {
        using var e = new Env();
        Assert.Equal(expected, new DeployService(e.S, e.Adb).BuildFileSteps(e.P, stage).Count);
    }

    [Fact]
    public async Task SingleStage_OnlyTouchesItsTarget()
    {
        using var e = new Env();
        foreach (var step in new DeployService(e.S, e.Adb).BuildFileSteps(e.P, DeployStage.CheckIn))
            Assert.True(await step.RunAsync(default), step.Message);
        Assert.True(File.Exists(Path.Combine(e.S.CheckIn.TargetFolder, "CheckIn.exe")));
        Assert.False(Directory.Exists(e.S.Server.TargetFolder));
        Assert.False(Directory.Exists(e.S.VenueTargetPico));
    }

    [Fact]
    public void Venue_RenamedAndRoutedByDevice()
    {
        using var e = new Env();
        e.S.VenueTargetFileName = "venue.json";
        e.P.Device = DeviceType.HTC;
        new DeployService(e.S, e.Adb).DeployVenue(e.P);
        Assert.True(File.Exists(Path.Combine(e.S.VenueTargetHtc, "venue.json")));
    }

    private sealed class FakeProcesses(params RunningProcess[] running) : IRunningProcesses
    {
        public IReadOnlyList<RunningProcess> FindInFolder(string folder) => running;
        public IReadOnlyList<RunningProcess> Kill(IEnumerable<RunningProcess> processes, TimeSpan wait) => [];
    }

    [Fact]
    public void App_ProgramStillRunning_ClearMessage_AndNothingDeleted()
    {
        using var e = new Env();
        var existing = e.T.File("local/server/Server.exe");
        var svc = new DeployService(e.S, e.Adb, new FakeProcesses(new RunningProcess(42, "Server", existing)));
        var ex = Assert.Throws<InvalidOperationException>(() => svc.DeployApp(ComponentKind.Server, "3.0", default));
        Assert.Contains("Server.exe (PID 42)", ex.Message);
        Assert.Contains("Rien n'a été supprimé", ex.Message);
        Assert.True(File.Exists(existing));
    }

    [Fact]
    public void App_NoProgramRunning_Deploys()
    {
        using var e = new Env();
        var r = new DeployService(e.S, e.Adb, new FakeProcesses()).DeployApp(ComponentKind.Server, "3.0", default);
        Assert.NotEqual(StepStatus.Error, r.Status);
    }

    [Fact]
    public void RunningProcesses_EmptyOrMissingFolder_FindsNothing()
    {
        Assert.Empty(new RunningProcesses().FindInFolder(""));
        Assert.Empty(new RunningProcesses().FindInFolder(Path.Combine(Path.GetTempPath(), "gc-missing-" + Guid.NewGuid())));
    }

    [Fact]
    public void App_MissingDriveFolder_DoesNotClearTarget()
    {
        using var e = new Env();
        var existing = e.T.File("local/server/precious.cfg");
        e.S.Server.Versions[0].DriveFolder = e.T.Sub("drive", "does-not-exist");
        var svc = new DeployService(e.S, e.Adb);
        Assert.Throws<DirectoryNotFoundException>(() => svc.DeployApp(ComponentKind.Server, "3.0", default));
        Assert.True(File.Exists(existing));
    }

    [Fact]
    public void App_ExeMissingAfterCopy_IsWarning()
    {
        using var e = new Env();
        e.S.CheckIn.Versions[0].ExeName = "Wrong.exe";
        var r = new DeployService(e.S, e.Adb).DeployApp(ComponentKind.CheckIn, "1.0", default);
        Assert.Equal(StepStatus.Warning, r.Status);
    }

    [Fact]
    public void Configs_SetsPackageVersion_InCopyOnly_KeepingFormatting()
    {
        using var e = new Env();
        e.P.BuildVersion = "0.8.28";
        var r = new DeployService(e.S, e.Adb).DeployConfigs(e.P, default);
        Assert.Equal(StepStatus.Success, r.Status);
        Assert.Contains("PackageVersion = 0.8.28", r.Message);
        var copied = File.ReadAllText(Path.Combine(e.S.ConfigRoot, "Space", "config.global.json"));
        Assert.Equal(Env.GlobalJson.Replace("\"0.0.1\"", "\"0.8.28\""), copied);
        Assert.Equal(Env.GlobalJson, File.ReadAllText(Path.Combine(e.P.ConfigSourceFolder, "config.global.json")));   // source intacte
    }

    [Fact]
    public void Configs_NoGlobalConfig_IsWarning()
    {
        using var e = new Env();
        File.Delete(Path.Combine(e.P.ConfigSourceFolder, "config.global.json"));
        var r = new DeployService(e.S, e.Adb).DeployConfigs(e.P, default);
        Assert.Equal(StepStatus.Warning, r.Status);
        Assert.Contains("introuvable", r.Message);
    }

    [Fact]
    public void Configs_FieldMissing_IsWarning()
    {
        using var e = new Env();
        File.WriteAllText(Path.Combine(e.P.ConfigSourceFolder, "config.global.json"), "{ \"Other\": 1 }");
        var r = new DeployService(e.S, e.Adb).DeployConfigs(e.P, default);
        Assert.Equal(StepStatus.Warning, r.Status);
        Assert.Contains("absent", r.Message);
    }

    [Fact]
    public void ConfigPatcher_KeepsBom_AndReplacesNonStringValue()
    {
        using var t = new TempDir();
        var f = t.File("c.json");
        File.WriteAllBytes(f, [0xEF, 0xBB, 0xBF, .. System.Text.Encoding.UTF8.GetBytes("{\"PackageVersion\":null}")]);
        Assert.Equal(1, ConfigPatcher.SetField(f, "PackageVersion", "0.4.0-dev1"));
        var bytes = File.ReadAllBytes(f);
        Assert.Equal(0xEF, bytes[0]);
        Assert.Equal("{\"PackageVersion\":\"0.4.0-dev1\"}", System.Text.Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3));
    }

    private static async Task<List<DeployStep>> RunDaemon(Env e, params AdbDevice[] devices)
    {
        var steps = new DeployService(e.S, e.Adb).BuildDaemonSteps(e.P, devices);
        foreach (var s in steps) await s.RunAsync(default);
        return steps;
    }

    private static readonly AdbDevice HeadsetA = new("A", "device", "Pico 4", "");

    [Fact]
    public async Task Daemon_InstallsInPlace_ThenGrantsRights_InOrder()
    {
        using var e = new Env();
        e.P.DaemonVersion = "1.2";
        var steps = await RunDaemon(e, HeadsetA);
        Assert.All(steps, s => Assert.Equal(StepStatus.Success, s.Status));
        Assert.Equal("com.LucidRealities.Daemon  (daemon-1.2.apk)", steps[0].Message);
        Assert.Equal(
        [
            "install A daemon-1.2.apk",
            "shell A dpm set-device-owner com.LucidRealities.Daemon/com.lucidrealities.daemon.DaemonAdminReceiver",
            "shell A appops set com.LucidRealities.Daemon SYSTEM_ALERT_WINDOW allow",
            "shell A appops set com.LucidRealities.Daemon GET_USAGE_STATS allow",
            "shell A settings put secure accessibility_enabled 1",
            "shell A settings put secure enabled_accessibility_services com.LucidRealities.Daemon/com.lucidrealities.daemon.DaemonAccessibilityService",
        ], e.Adb.Log);   // pas de désinstallation : un « device owner » ne peut pas l'être
    }

    [Fact]
    public async Task Daemon_DeviceOwnerFails_IsOnlyWarning()
    {
        using var e = new Env();
        e.P.DaemonVersion = "1.2";
        e.Adb.ShellFailures["set-device-owner"] = "java.lang.IllegalStateException: Not allowed to set the device owner because there are already some accounts";
        var steps = await RunDaemon(e, HeadsetA);
        Assert.Equal(StepStatus.Warning, steps[^1].Status);
        Assert.Contains("4/5", steps[^1].Message);
    }

    private const string AlreadyOwner = "Exception occurred while executing 'set-device-owner':\njava.lang.IllegalStateException: Trying to set the device owner, but device owner is already set.\n\tat com.android.server.devicepolicy.DevicePolicyManagerService.enforceCanSetDeviceOwnerLocked(DevicePolicyManagerService.java:9493)";

    [Fact]
    public async Task Daemon_DeviceOwnerAlreadyOurs_IsSuccess_EvenIfRequired()
    {
        using var e = new Env();
        e.P.DaemonVersion = "1.2";
        e.S.DaemonCommands[0].Required = true;
        e.Adb.ShellFailures["set-device-owner"] = AlreadyOwner;
        e.Adb.ShellOutputs["dumpsys device_policy"] = "Device Owner:\n  admin=ComponentInfo{com.LucidRealities.Daemon/com.lucidrealities.daemon.DaemonAdminReceiver}";
        var steps = await RunDaemon(e, HeadsetA);
        Assert.Equal(StepStatus.Success, steps[^1].Status);
        Assert.Contains("Device owner déjà en place", steps[^1].Message);
    }

    [Fact]
    public async Task Daemon_DeviceOwnerIsAnotherApp_IsError_WithShortMessage()
    {
        using var e = new Env();
        e.P.DaemonVersion = "1.2";
        e.S.DaemonCommands[0].Required = true;
        e.Adb.ShellFailures["set-device-owner"] = AlreadyOwner;
        e.Adb.ShellOutputs["dumpsys device_policy"] = "Device Owner:\n  admin=ComponentInfo{com.other.mdm/.Admin}";
        var steps = await RunDaemon(e, HeadsetA);
        Assert.Equal(StepStatus.Error, steps[^1].Status);
        Assert.Contains("java.lang.IllegalStateException: Trying to set the device owner, but device owner is already set.", steps[^1].Message);
        Assert.DoesNotContain("enforceCanSetDeviceOwnerLocked", steps[^1].Message);
    }

    [Fact]
    public async Task Daemon_RequiredRightFails_IsError()
    {
        using var e = new Env();
        e.P.DaemonVersion = "1.2";
        e.Adb.ShellFailures["GET_USAGE_STATS"] = "Error: Unknown operation";
        var steps = await RunDaemon(e, HeadsetA);
        Assert.Equal(StepStatus.Error, steps[^1].Status);
        Assert.Contains("GET_USAGE_STATS", steps[^1].Message);
        Assert.Contains(e.Adb.Log, l => l.Contains("enabled_accessibility_services"));   // les autres commandes sont quand même passées
    }

    [Fact]
    public async Task Daemon_UpdateRefused_UninstallsThenReinstalls()
    {
        using var e = new Env();
        e.P.DaemonVersion = "1.2";
        e.Adb.Installed.Add("A/com.LucidRealities.Daemon");
        e.Adb.FailInstallTimes = 1;
        var steps = await RunDaemon(e, HeadsetA);
        Assert.Equal(StepStatus.Warning, steps[1].Status);
        Assert.Equal(["uninstall A com.LucidRealities.Daemon", "install A daemon-1.2.apk"], e.Adb.Log.Take(2));
    }

    [Fact]
    public async Task Daemon_UpdateRefused_AndDeviceOwnerBlocksUninstall_ClearError()
    {
        using var e = new Env();
        e.P.DaemonVersion = "1.2";
        e.Adb.Installed.Add("A/com.LucidRealities.Daemon");
        e.Adb.FailInstallTimes = 1;
        e.Adb.FailUninstall = true;
        var steps = await RunDaemon(e, HeadsetA);
        Assert.Equal(StepStatus.Error, steps[1].Status);
        Assert.Contains("device owner", steps[1].Message);
        Assert.Equal(StepStatus.Error, steps[2].Status);   // droits non tentés
        Assert.DoesNotContain(e.Adb.Log, l => l.StartsWith("shell"));
    }

    [Fact]
    public void Daemon_NoVersionInProfile_Skipped()
    {
        using var e = new Env();
        var steps = new DeployService(e.S, e.Adb).BuildDaemonSteps(e.P, [HeadsetA]);
        Assert.Equal(StepStatus.Skipped, Assert.Single(steps).Status);
    }

    [Fact]
    public void DaemonCommand_StripsAdbShellPrefix()
    {
        Assert.Equal("appops set x Y allow", new DaemonCommand { Command = "  adb shell appops set x Y allow" }.ShellCommand);
        Assert.Equal("settings put secure a 1", new DaemonCommand { Command = "settings put secure a 1" }.ShellCommand);
    }

    [Fact]
    public async Task FailedStep_IsReportedAsError()
    {
        using var e = new Env();
        e.S.ConfigRoot = "";
        var step = new DeployService(e.S, e.Adb).BuildFileSteps(e.P).Single(s => s.Title == "Configs");
        Assert.False(await step.RunAsync(default));
        Assert.Equal(StepStatus.Error, step.Status);
        Assert.Contains("config", step.Message);
    }

    [Fact]
    public async Task InstallSteps_UninstallIfPresent_ThenInstall_OnEachHeadset()
    {
        using var e = new Env();
        e.Adb.Installed.Add("A/com.studio.space");
        var devices = new[] { new AdbDevice("A", "device", "Pico 4", ""), new AdbDevice("B", "device", "Pico 4", "") };
        var steps = new DeployService(e.S, e.Adb).BuildInstallSteps(e.P, devices);
        Assert.Equal(5, steps.Count);
        foreach (var s in steps) Assert.True(await s.RunAsync(default), s.Message);
        Assert.Equal(["uninstall A com.studio.space", "install A space-1.5.apk", "install B space-1.5.apk"], e.Adb.Log);
        Assert.Contains("n'était pas installé", steps[3].Message);
    }

    [Fact]
    public void Package_ApkIsAuthoritative_FieldIsFallback()
    {
        using var e = new Env();
        var svc = new DeployService(e.S, e.Adb);
        var b = e.S.Builds[0];

        b.PackageOverride = "";
        Assert.Equal(("com.studio.space", ""), svc.ResolvePackageName(b));

        b.PackageOverride = "com.old.name";   // champ obsolète : l'APK l'emporte, avec avertissement
        var (pkg, note) = svc.ResolvePackageName(b);
        Assert.Equal("com.studio.space", pkg);
        Assert.Contains("com.old.name", note);

        File.WriteAllText(b.ApkPath, "pas un zip");   // APK illisible : on se rabat sur le champ
        Assert.Equal("com.old.name", svc.ResolvePackageName(b).Package);

        b.PackageOverride = "";
        Assert.ThrowsAny<Exception>(() => svc.ResolvePackageName(b));
    }

    [Fact]
    public async Task InstallSteps_InstallFailure_IsRed()
    {
        using var e = new Env();
        e.Adb.FailInstall = true;
        var steps = new DeployService(e.S, e.Adb).BuildInstallSteps(e.P, [new AdbDevice("A", "device", "", "")]);
        foreach (var s in steps) await s.RunAsync(default);
        Assert.Equal(StepStatus.Error, steps[^1].Status);
        Assert.Contains("INSTALL_FAILED", steps[^1].Message);
    }

    [Fact]
    public async Task Launch_StartsServerMonitoringCheckIn()
    {
        using var e = new Env();
        var svc = new DeployService(e.S, e.Adb);
        foreach (var step in svc.BuildFileSteps(e.P)) await step.RunAsync(default);
        var launcher = new FakeLauncher();
        foreach (var step in new LaunchService(e.S, launcher).BuildLaunchSteps(e.P))
            Assert.True(await step.RunAsync(default), step.Message);
        Assert.Equal(["Server.exe", "Monitoring.exe", "CheckIn.exe"], launcher.Started.Select(Path.GetFileName));
    }

    [Fact]
    public async Task Launch_MissingExe_IsError()
    {
        using var e = new Env();
        var step = new LaunchService(e.S, new FakeLauncher()).BuildLaunchSteps(e.P)[0];
        Assert.False(await step.RunAsync(default));
        Assert.Contains("introuvable", step.Message);
    }

    [Fact]
    public async Task Launch_StartsDaemon_OnReadyHeadsetsOnly()
    {
        using var e = new Env();
        e.P.DaemonVersion = "1.2";
        e.Adb.Devices.Add(new AdbDevice("A", "device", "Pico 4", ""));
        e.Adb.Devices.Add(new AdbDevice("B", "unauthorized", "", ""));
        var steps = await new LaunchService(e.S, new FakeLauncher()).BuildDaemonLaunchStepsAsync(e.P, e.Adb);
        var step = Assert.Single(steps);
        Assert.True(await step.RunAsync(default), step.Message);
        Assert.Equal(["shell A monkey -p com.LucidRealities.Daemon -c android.intent.category.LAUNCHER 1"], e.Adb.Log);
    }

    [Fact]
    public async Task Launch_Daemon_CustomCommand_NoHeadset_NoDaemon()
    {
        using var e = new Env();
        var launch = new LaunchService(e.S, new FakeLauncher());
        Assert.Empty(await launch.BuildDaemonLaunchStepsAsync(e.P, e.Adb));          // pas de daemon dans le profil

        e.P.DaemonVersion = "1.2";
        Assert.Equal(StepStatus.Warning, Assert.Single(await launch.BuildDaemonLaunchStepsAsync(e.P, e.Adb)).Status);   // aucun casque

        e.Adb.Devices.Add(new AdbDevice("A", "device", "", ""));
        e.S.DaemonLaunchCommand = "adb shell am start-foreground-service {package}/.DaemonService";
        e.Adb.ShellFailures["am start"] = "Error: Not found; no service started.";
        var step = Assert.Single(await launch.BuildDaemonLaunchStepsAsync(e.P, e.Adb));
        Assert.False(await step.RunAsync(default));
        Assert.Contains("am start-foreground-service com.LucidRealities.Daemon/.DaemonService", step.Message);
    }
}
