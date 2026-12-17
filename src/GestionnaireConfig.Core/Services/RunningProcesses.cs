using System.Diagnostics;

namespace GestionnaireConfig.Core.Services;

public sealed record RunningProcess(int Pid, string Name, string? Path)
{
    /// <summary>Chemin lu et confirmé dans le dossier (sinon : même nom qu'un .exe du dossier, probable).</summary>
    public bool Confirmed => Path is not null;
    public override string ToString() => $"{Name}.exe (PID {Pid}){(Confirmed ? "" : " — probable, même nom")}";
}

/// <summary>Programmes en cours d'exécution depuis un dossier (ils bloquent sa suppression : « Access denied »).</summary>
public interface IRunningProcesses
{
    IReadOnlyList<RunningProcess> FindInFolder(string folder);
    /// <summary>Ferme les programmes ; renvoie ceux qui tournent encore.</summary>
    IReadOnlyList<RunningProcess> Kill(IEnumerable<RunningProcess> processes, TimeSpan wait);
}

public sealed class RunningProcesses : IRunningProcesses
{
    public IReadOnlyList<RunningProcess> FindInFolder(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return [];
        var full = System.IO.Path.GetFullPath(folder);
        // Noms candidats : les .exe présents dans le dossier (pour les processus dont on ne peut pas lire le chemin)
        var exeNames = Directory.EnumerateFiles(full, "*.exe", SearchOption.AllDirectories)
            .Select(System.IO.Path.GetFileNameWithoutExtension).OfType<string>()
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var found = new List<RunningProcess>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                string? path = null;
                try { path = p.MainModule?.FileName; } catch { /* processus protégé ou élevé : chemin illisible */ }
                var inFolder = path is not null
                    ? FileOperations.IsSameOrInside(path, full)
                    : exeNames.Contains(p.ProcessName);
                if (inFolder) found.Add(new RunningProcess(p.Id, p.ProcessName, path));
            }
        }
        return found;
    }

    public IReadOnlyList<RunningProcess> Kill(IEnumerable<RunningProcess> processes, TimeSpan wait)
    {
        var still = new List<RunningProcess>();
        foreach (var rp in processes)
        {
            try
            {
                using var p = Process.GetProcessById(rp.Pid);
                p.Kill(entireProcessTree: true);
                if (!p.WaitForExit((int)wait.TotalMilliseconds)) still.Add(rp);
            }
            catch (ArgumentException) { /* déjà terminé */ }
            catch { still.Add(rp); }
        }
        return still;
    }
}
