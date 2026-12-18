using System.IO.Compression;
using System.Text;
using GestionnaireConfig.Core.Services;

namespace GestionnaireConfig.Core.Tests;

/// <summary>Dossier temporaire propre à un test, supprimé à la fin.</summary>
public sealed class TempDir : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "gc-tests-" + Guid.NewGuid().ToString("N"));
    public TempDir() => Directory.CreateDirectory(Path);
    public string Sub(params string[] parts) => System.IO.Path.Combine([Path, .. parts]);
    public string File(string relative, string content = "x")
    {
        var f = Sub(relative.Split('/'));
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(f)!);
        System.IO.File.WriteAllText(f, content);
        return f;
    }
    public void Dispose() { try { Directory.Delete(Path, true); } catch { } }
}

/// <summary>Génère un AndroidManifest.xml binaire minimal (format AXML).</summary>
public static class AxmlBuilder
{
    public static byte[] Manifest(string package, bool utf8 = false, bool typedOnly = false, int versionCode = 42, string? versionName = null)
    {
        string[] strings = versionName is null
            ? ["versionCode", "manifest", "package", package]
            : ["versionCode", "manifest", "package", package, "versionName", versionName];
        var pool = StringPool(strings, utf8);
        var attrCount = versionName is null ? 2 : 3;

        var el = new MemoryStream();
        var w = new BinaryWriter(el);
        // ResXMLTree_node
        w.Write((ushort)0x0102); w.Write((ushort)16); w.Write(0); w.Write(1); w.Write(-1);
        // ResXMLTree_attrExt
        w.Write(-1); w.Write(1); w.Write((ushort)20); w.Write((ushort)20); w.Write((ushort)attrCount);
        w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)0);
        // attribut 0 : versionCode (entier)
        w.Write(-1); w.Write(0); w.Write(-1); w.Write((ushort)8); w.Write((byte)0); w.Write((byte)0x10); w.Write(versionCode);
        // attribut 1 : package (chaîne)
        w.Write(-1); w.Write(2); w.Write(typedOnly ? -1 : 3); w.Write((ushort)8); w.Write((byte)0); w.Write((byte)0x03); w.Write(3);
        // attribut 2 : versionName (chaîne)
        if (versionName is not null) { w.Write(-1); w.Write(4); w.Write(5); w.Write((ushort)8); w.Write((byte)0); w.Write((byte)0x03); w.Write(5); }
        var elBytes = el.ToArray();
        BitConverter.GetBytes(elBytes.Length).CopyTo(elBytes, 4);

        var o = new MemoryStream();
        var ow = new BinaryWriter(o);
        ow.Write((ushort)0x0003); ow.Write((ushort)8); ow.Write(8 + pool.Length + elBytes.Length);
        ow.Write(pool); ow.Write(elBytes);
        return o.ToArray();
    }

    private static byte[] StringPool(string[] strings, bool utf8)
    {
        var data = new MemoryStream();
        var offsets = new List<int>();
        foreach (var s in strings)
        {
            offsets.Add((int)data.Length);
            if (utf8)
            {
                var b = Encoding.UTF8.GetBytes(s);
                data.WriteByte((byte)s.Length); data.WriteByte((byte)b.Length); data.Write(b); data.WriteByte(0);
            }
            else
            {
                data.Write(BitConverter.GetBytes((ushort)s.Length)); data.Write(Encoding.Unicode.GetBytes(s)); data.Write(new byte[2]);
            }
        }
        while (data.Length % 4 != 0) data.WriteByte(0);
        const int headerSize = 28;
        var stringsStart = headerSize + 4 * strings.Length;
        var o = new MemoryStream();
        var w = new BinaryWriter(o);
        w.Write((ushort)0x0001); w.Write((ushort)headerSize); w.Write(stringsStart + (int)data.Length); w.Write(strings.Length); w.Write(0);
        w.Write(utf8 ? 0x100 : 0); w.Write(stringsStart); w.Write(0);
        foreach (var off in offsets) w.Write(off);
        w.Write(data.ToArray());
        return o.ToArray();
    }

    public static string WriteApk(string path, string package, int versionCode = 42, string? versionName = null)
    {
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        using (var s = zip.CreateEntry("AndroidManifest.xml").Open()) s.Write(Manifest(package, versionCode: versionCode, versionName: versionName));
        using (var s = zip.CreateEntry("classes.dex").Open()) s.Write(new byte[] { 1, 2, 3 });
        return path;
    }
}

public sealed class FakeRunner : IProcessRunner
{
    public List<string[]> Calls { get; } = new();
    public List<string> FileNames { get; } = new();
    public Func<string[], ProcessResult> Handler { get; set; } = _ => new ProcessResult(0, "", "");

    public Task<ProcessResult> RunAsync(string fileName, IEnumerable<string> args, TimeSpan timeout, CancellationToken ct = default)
    {
        var a = args.ToArray();
        FileNames.Add(fileName);
        Calls.Add(a);
        return Task.FromResult(Handler(a));
    }
}

public sealed class FakeAdb : IAdbClient
{
    public HashSet<string> Installed { get; } = new();
    public List<string> Log { get; } = new();
    public bool FailInstall { get; set; }

    public Task<IReadOnlyList<AdbDevice>> GetDevicesAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<AdbDevice>>(Devices);
    public Task<bool> IsPackageInstalledAsync(string serial, string package, CancellationToken ct = default) =>
        Task.FromResult(Installed.Contains(serial + "/" + package));
    public Task UninstallAsync(string serial, string package, CancellationToken ct = default)
    {
        if (FailUninstall) throw new InvalidOperationException("Échec de la désinstallation : DELETE_FAILED_DEVICE_POLICY_MANAGER");
        Log.Add($"uninstall {serial} {package}");
        Installed.Remove(serial + "/" + package);
        return Task.CompletedTask;
    }
    /// <summary>Nombre d'échecs d'installation à simuler avant de réussir (ex. 1 = la mise à jour sur place est refusée).</summary>
    public int FailInstallTimes { get; set; }
    public bool FailUninstall { get; set; }
    /// <summary>Commandes shell qui échouent (sous-chaîne → message).</summary>
    public Dictionary<string, string> ShellFailures { get; } = new();
    /// <summary>Sortie de commandes shell précises (commande exacte → sortie).</summary>
    public Dictionary<string, string> ShellOutputs { get; } = new();

    public Task InstallAsync(string serial, string apkPath, CancellationToken ct = default)
    {
        if (FailInstall) throw new InvalidOperationException("Échec de l'installation : INSTALL_FAILED_INSUFFICIENT_STORAGE");
        if (FailInstallTimes > 0) { FailInstallTimes--; throw new InvalidOperationException("Échec de l'installation : INSTALL_FAILED_UPDATE_INCOMPATIBLE"); }
        Log.Add($"install {serial} {System.IO.Path.GetFileName(apkPath)}");
        return Task.CompletedTask;
    }

    /// <summary>Versions installées : "serial/package" → version.</summary>
    public Dictionary<string, InstalledApp> Versions { get; } = new();
    public List<AdbDevice> Devices { get; } = new();

    public Task<InstalledApp?> GetInstalledAppAsync(string serial, string package, CancellationToken ct = default) =>
        Task.FromResult(Versions.TryGetValue(serial + "/" + package, out var v) ? v : null);

    public Task<string> ShellAsync(string serial, string command, CancellationToken ct = default)
    {
        Log.Add($"shell {serial} {command}");
        var fail = ShellFailures.FirstOrDefault(f => command.Contains(f.Key));
        if (fail.Key is not null) throw new InvalidOperationException(fail.Value);
        return Task.FromResult(ShellOutputs.TryGetValue(command, out var o) ? o : "");
    }
}

public sealed class FakeLauncher : IAppLauncher
{
    public List<string> Started { get; } = new();
    public void Start(string exePath, string workingDirectory) => Started.Add(exePath);
}
