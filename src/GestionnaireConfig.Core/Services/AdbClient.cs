namespace GestionnaireConfig.Core.Services;

public sealed record AdbDevice(string Serial, string State, string Model, string Product)
{
    public bool IsReady => State == "device";

    public string StateLabel => State switch
    {
        "device" => "Prêt",
        "unauthorized" => "Non autorisé (accepter le débogage USB dans le casque)",
        "offline" => "Hors ligne",
        _ => State
    };
}

public interface IAdbClient
{
    Task<IReadOnlyList<AdbDevice>> GetDevicesAsync(CancellationToken ct = default);
    Task<bool> IsPackageInstalledAsync(string serial, string package, CancellationToken ct = default);
    Task UninstallAsync(string serial, string package, CancellationToken ct = default);
    Task InstallAsync(string serial, string apkPath, CancellationToken ct = default);
    /// <summary>« adb shell &lt;command&gt; » ; lève une exception si la commande échoue.</summary>
    Task<string> ShellAsync(string serial, string command, CancellationToken ct = default);
    /// <summary>Version installée d'une app sur le casque (null = app absente).</summary>
    Task<InstalledApp?> GetInstalledAppAsync(string serial, string package, CancellationToken ct = default);
}

public sealed record InstalledApp(string? VersionName, long? VersionCode)
{
    public string Label => $"{VersionName ?? "?"}{(VersionCode is null ? "" : $" (code {VersionCode})")}";
}

public sealed class AdbClient : IAdbClient
{
    private readonly IProcessRunner _runner;
    private readonly string _adb;
    private readonly string[] _installOptions;

    public AdbClient(string adbPath, string installOptions, IProcessRunner? runner = null)
    {
        _adb = string.IsNullOrWhiteSpace(adbPath) ? "adb" : Environment.ExpandEnvironmentVariables(adbPath.Trim().Trim('"'));
        _installOptions = (installOptions ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        _runner = runner ?? new ProcessRunner();
    }

    private Task<ProcessResult> Run(TimeSpan timeout, CancellationToken ct, params string[] args) =>
        _runner.RunAsync(_adb, args, timeout, ct);

    public async Task<IReadOnlyList<AdbDevice>> GetDevicesAsync(CancellationToken ct = default)
    {
        var r = await Run(TimeSpan.FromSeconds(30), ct, "devices", "-l");
        if (r.ExitCode != 0) throw new InvalidOperationException($"adb devices a échoué : {r.Output}");
        return ParseDevices(r.StdOut);
    }

    public static List<AdbDevice> ParseDevices(string output)
    {
        var list = new List<AdbDevice>();
        foreach (var raw in output.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('*') || line.StartsWith("List of devices", StringComparison.OrdinalIgnoreCase))
                continue;
            var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) continue;
            string Prop(string key) => parts.Skip(2).FirstOrDefault(p => p.StartsWith(key + ":"))?[(key.Length + 1)..] ?? "";
            list.Add(new AdbDevice(parts[0], parts[1], Prop("model").Replace('_', ' '), Prop("product")));
        }
        return list;
    }

    public async Task<bool> IsPackageInstalledAsync(string serial, string package, CancellationToken ct = default)
    {
        var r = await Run(TimeSpan.FromSeconds(30), ct, "-s", serial, "shell", "pm", "list", "packages", package);
        if (r.ExitCode != 0) throw new InvalidOperationException($"Impossible d'interroger le casque : {r.Output}");
        return r.StdOut.Split('\n').Any(l => l.Trim() == "package:" + package);
    }

    public async Task UninstallAsync(string serial, string package, CancellationToken ct = default)
    {
        var r = await Run(TimeSpan.FromMinutes(2), ct, "-s", serial, "uninstall", package);
        if (r.ExitCode != 0 || !r.Output.Contains("Success", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Échec de la désinstallation : {r.Output}");
    }

    public async Task InstallAsync(string serial, string apkPath, CancellationToken ct = default)
    {
        var args = new List<string> { "-s", serial, "install" };
        args.AddRange(_installOptions);
        args.Add(apkPath);
        var r = await _runner.RunAsync(_adb, args, TimeSpan.FromMinutes(15), ct);
        if (r.ExitCode != 0 || !r.Output.Contains("Success", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Échec de l'installation : {r.Output}");
    }

    public async Task<string> ShellAsync(string serial, string command, CancellationToken ct = default)
    {
        var r = await Run(TimeSpan.FromMinutes(1), ct, "-s", serial, "shell", command);
        if (r.ExitCode != 0 || LooksLikeShellError(r.Output))
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(r.Output) ? $"code de sortie {r.ExitCode}" : r.Output);
        return r.Output;
    }

    /// <summary>Certaines commandes (dpm, appops, settings) signalent l'erreur dans la sortie, parfois avec un code 0.</summary>
    public static bool LooksLikeShellError(string output) =>
        output.Contains("Exception", StringComparison.Ordinal) ||
        output.Contains("Error:", StringComparison.OrdinalIgnoreCase) ||
        output.Contains("Failure", StringComparison.Ordinal) ||
        output.Contains("Unknown command", StringComparison.OrdinalIgnoreCase) ||
        output.Contains("not found", StringComparison.OrdinalIgnoreCase) ||
        output.Contains("Permission denied", StringComparison.OrdinalIgnoreCase) ||
        output.Contains("monkey aborted", StringComparison.OrdinalIgnoreCase);

    public async Task<InstalledApp?> GetInstalledAppAsync(string serial, string package, CancellationToken ct = default)
    {
        if (!await IsPackageInstalledAsync(serial, package, ct)) return null;
        var r = await Run(TimeSpan.FromSeconds(30), ct, "-s", serial, "shell", "dumpsys", "package", package);
        if (r.ExitCode != 0) throw new InvalidOperationException($"Impossible de lire la version sur le casque : {r.Output}");
        return ParseDumpsysVersion(r.StdOut);
    }

    /// <summary>Extrait versionName / versionCode de « dumpsys package » (première occurrence = version installée).</summary>
    public static InstalledApp ParseDumpsysVersion(string output)
    {
        var name = System.Text.RegularExpressions.Regex.Match(output, @"versionName=(\S+)");
        var code = System.Text.RegularExpressions.Regex.Match(output, @"versionCode=(\d+)");
        return new InstalledApp(name.Success ? name.Groups[1].Value : null, code.Success ? long.Parse(code.Groups[1].Value) : null);
    }
}
