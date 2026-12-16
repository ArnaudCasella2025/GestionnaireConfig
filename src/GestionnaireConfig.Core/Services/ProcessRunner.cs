using System.Diagnostics;
using System.Text;

namespace GestionnaireConfig.Core.Services;

public sealed record ProcessResult(int ExitCode, string StdOut, string StdErr)
{
    public string Output => (StdOut + "\n" + StdErr).Trim();
}

public interface IProcessRunner
{
    Task<ProcessResult> RunAsync(string fileName, IEnumerable<string> args, TimeSpan timeout, CancellationToken ct = default);
}

public sealed class ProcessRunner : IProcessRunner
{
    public async Task<ProcessResult> RunAsync(string fileName, IEnumerable<string> args, TimeSpan timeout, CancellationToken ct = default)
    {
        var psi = new ProcessStartInfo(fileName)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var a in args) psi.ArgumentList.Add(a);

        using var p = new Process { StartInfo = psi };
        try { p.Start(); }
        catch (Exception ex) { throw new InvalidOperationException($"Impossible de lancer « {fileName} » : {ex.Message}", ex); }

        var stdout = p.StandardOutput.ReadToEndAsync(ct);
        var stderr = p.StandardError.ReadToEndAsync(ct);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try { await p.WaitForExitAsync(cts.Token); }
        catch (OperationCanceledException)
        {
            try { p.Kill(entireProcessTree: true); } catch { /* déjà terminé */ }
            if (ct.IsCancellationRequested) throw;
            throw new TimeoutException($"« {fileName} » ne répond pas (délai de {timeout.TotalSeconds:0} s dépassé).");
        }
        return new ProcessResult(p.ExitCode, await stdout, await stderr);
    }
}

/// <summary>Lancement d'un exécutable détaché (pour Launch).</summary>
public interface IAppLauncher
{
    void Start(string exePath, string workingDirectory);
}

public sealed class AppLauncher : IAppLauncher
{
    public void Start(string exePath, string workingDirectory) =>
        Process.Start(new ProcessStartInfo(exePath) { WorkingDirectory = workingDirectory, UseShellExecute = true });
}
