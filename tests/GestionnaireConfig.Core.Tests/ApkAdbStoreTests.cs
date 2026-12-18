using GestionnaireConfig.Core.Models;
using GestionnaireConfig.Core.Services;

namespace GestionnaireConfig.Core.Tests;

public class ApkReaderTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void ReadsPackageFromBinaryManifest(bool utf8, bool typedOnly) =>
        Assert.Equal("com.example.vr", ApkReader.ReadPackageNameFromManifest(AxmlBuilder.Manifest("com.example.vr", utf8, typedOnly)));

    [Fact]
    public void ReadsPackageFromApk()
    {
        using var t = new TempDir();
        var apk = AxmlBuilder.WriteApk(t.Sub("app.apk"), "com.studio.game");
        Assert.Equal("com.studio.game", ApkReader.ReadPackageName(apk));
    }

    [Fact]
    public void InvalidFile_Throws()
    {
        using var t = new TempDir();
        Assert.Throws<FileNotFoundException>(() => ApkReader.ReadPackageName(t.Sub("none.apk")));
        Assert.ThrowsAny<Exception>(() => ApkReader.ReadPackageName(t.File("bad.apk", "not a zip")));
    }

    /// <summary>Vérification sur un vrai APK si GC_REAL_APK est défini ("chemin|package attendu").</summary>
    [Fact]
    public void RealApk_IfProvided()
    {
        var spec = Environment.GetEnvironmentVariable("GC_REAL_APK");
        if (string.IsNullOrEmpty(spec)) return;
        var parts = spec.Split('|');
        Assert.Equal(parts[1], ApkReader.ReadPackageName(parts[0]));
    }
}

public class AdbClientTests
{
    [Fact]
    public void ParseDevices()
    {
        const string output = "* daemon not running; starting now at tcp:5037\n" +
                              "* daemon started successfully\n" +
                              "List of devices attached\n" +
                              "PA7L10MGF2080123A\tdevice usb:1-1 product:A8150 model:Pico_4 device:PICOA8150 transport_id:1\n" +
                              "HT85G1A00123\tunauthorized usb:1-2 transport_id:2\n" +
                              "192.168.1.20:5555\toffline product:x model:VIVE_Focus_3 device:y transport_id:3\n\n";
        var d = AdbClient.ParseDevices(output);
        Assert.Equal(3, d.Count);
        Assert.Equal(("PA7L10MGF2080123A", "Pico 4", true), (d[0].Serial, d[0].Model, d[0].IsReady));
        Assert.False(d[1].IsReady);
        Assert.Equal("VIVE Focus 3", d[2].Model);
    }

    [Fact]
    public async Task AdbPath_ExpandsEnvironmentVariables_AndStripsQuotes()
    {
        Environment.SetEnvironmentVariable("GC_TEST_SDK", "/opt/sdk");
        var runner = new FakeRunner { Handler = _ => new ProcessResult(0, "List of devices attached\n", "") };
        var adb = new AdbClient("  \"%GC_TEST_SDK%/platform-tools/adb.exe\" ", "", runner);
        await adb.GetDevicesAsync();
        Assert.Equal("/opt/sdk/platform-tools/adb.exe", runner.FileNames[0]);
    }

    [Fact]
    public async Task Install_PassesOptions_AndDetectsFailure()
    {
        var runner = new FakeRunner { Handler = _ => new ProcessResult(0, "Performing Streamed Install\nSuccess", "") };
        var adb = new AdbClient("adb", "-r -g", runner);
        await adb.InstallAsync("S1", @"C:\apk\a.apk");
        Assert.Equal(["-s", "S1", "install", "-r", "-g", @"C:\apk\a.apk"], runner.Calls[0]);

        runner.Handler = _ => new ProcessResult(1, "", "adb: failed to install a.apk: Failure [INSTALL_FAILED_VERSION_DOWNGRADE]");
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => adb.InstallAsync("S1", "a.apk"));
        Assert.Contains("INSTALL_FAILED_VERSION_DOWNGRADE", ex.Message);
    }

    [Fact]
    public async Task Shell_PassesCommand_AndDetectsErrorInOutput()
    {
        var runner = new FakeRunner { Handler = _ => new ProcessResult(0, "", "") };
        var adb = new AdbClient("adb", "", runner);
        await adb.ShellAsync("S", "appops set com.x SYSTEM_ALERT_WINDOW allow");
        Assert.Equal(["-s", "S", "shell", "appops set com.x SYSTEM_ALERT_WINDOW allow"], runner.Calls[0]);

        runner.Handler = _ => new ProcessResult(0, "java.lang.IllegalStateException: Trying to set the device owner, but device owner is already set.", "");
        await Assert.ThrowsAsync<InvalidOperationException>(() => adb.ShellAsync("S", "dpm set-device-owner x/y"));
        runner.Handler = _ => new ProcessResult(255, "", "error: device offline");
        await Assert.ThrowsAsync<InvalidOperationException>(() => adb.ShellAsync("S", "settings put secure a 1"));
    }

    [Fact]
    public async Task IsPackageInstalled_ExactMatchOnly()
    {
        var runner = new FakeRunner { Handler = _ => new ProcessResult(0, "package:com.a.app.extra\npackage:com.a.app\n", "") };
        var adb = new AdbClient("adb", "", runner);
        Assert.True(await adb.IsPackageInstalledAsync("S", "com.a.app"));
        Assert.False(await adb.IsPackageInstalledAsync("S", "com.a"));
    }
}

public class StoreTests
{
    [Fact]
    public void Profile_SaveRename_RemovesOldFile()
    {
        using var t = new TempDir();
        var store = new ProfileStore(t.Sub("profiles"));
        var p = new Profile { Name = "Salle A", Device = DeviceType.HTC, MonitoringVersion = "2.1" };
        var path1 = store.Save(p);
        p.Name = "Salle B: test";
        var path2 = store.Save(p, path1);
        Assert.False(File.Exists(path1));
        Assert.EndsWith("Salle B_ test.json", path2);
        var loaded = Assert.Single(store.LoadAll());
        Assert.Equal(DeviceType.HTC, loaded.Profile.Device);
        Assert.Contains("\"HTC\"", File.ReadAllText(path2));
    }

    [Fact]
    public void Settings_RoundTrip()
    {
        using var t = new TempDir();
        var store = new SettingsStore(t.Path);
        var s = new AppSettings { ConfigRoot = @"C:\cfg" };
        s.Server.Versions.Add(new AppVersion { Version = "3.0", ExeName = "Server.exe" });
        s.CompatibilityRules.Add(new CompatibilityRule { SourceComponent = ComponentKind.Build, TargetOperator = VersionOperator.LessOrEqual });
        store.Save(s);
        var l = store.Load();
        Assert.Equal("Server.exe", l.Server.Versions[0].ExeName);
        Assert.Equal(ComponentKind.Build, l.CompatibilityRules[0].SourceComponent);
        Assert.Equal(Path.Combine(t.Path, "Profiles"), store.ResolveProfilesFolder(l));
    }

    [Fact]
    public void Settings_DaemonCommands_DefaultsForOldFile_AndEditsKept()
    {
        using var t = new TempDir();
        var store = new SettingsStore(t.Path);
        File.WriteAllText(store.SettingsPath, "{ \"ConfigRoot\": \"C:\\\\cfg\" }");   // ancien fichier, sans daemon
        var old = store.Load();
        Assert.Equal(5, old.DaemonCommands.Count);
        Assert.False(old.DaemonCommands[0].Required);

        old.DaemonCommands.RemoveAt(0);
        old.Daemons.Add(new BuildVersion { Version = "1.2", ApkName = "d.apk" });
        store.Save(old);
        var l = store.Load();
        Assert.Equal(4, l.DaemonCommands.Count);   // la suppression n'est pas annulée par les valeurs par défaut
        Assert.Equal("1.2", l.Daemons[0].Version);
    }
}
