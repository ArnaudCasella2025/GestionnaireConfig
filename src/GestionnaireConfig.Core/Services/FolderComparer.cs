namespace GestionnaireConfig.Core.Services;

/// <summary>Résultat d'une comparaison source (drive) ↔ copie locale.</summary>
public sealed class Comparison
{
    public int Compared { get; set; }
    public List<string> Missing { get; } = new();     // dans la source, absent en local
    public List<string> Different { get; } = new();   // présent des deux côtés, contenu différent
    public List<string> Extra { get; } = new();       // en local seulement (sans gravité : le déploiement ne les supprime pas toujours)
    public bool IsIdentical => Missing.Count == 0 && Different.Count == 0;

    public string Summary(string what)
    {
        static string List(List<string> l) => string.Join(", ", l.Take(5)) + (l.Count > 5 ? $" … (+{l.Count - 5})" : "");
        var parts = new List<string>();
        if (Missing.Count > 0) parts.Add($"{Missing.Count} manquant(s) en local : {List(Missing)}");
        if (Different.Count > 0) parts.Add($"{Different.Count} différent(s) : {List(Different)}");
        if (parts.Count == 0) parts.Add($"{Compared} {what} identique(s)");
        if (Extra.Count > 0) parts.Add($"{Extra.Count} fichier(s) en plus en local : {List(Extra)}");
        return string.Join(" — ", parts);
    }
}

public static class FolderComparer
{
    /// <summary>
    /// Compare deux fichiers octet par octet. <paramref name="expected"/> permet de transformer le contenu source
    /// (ex. config.global.json dont PackageVersion est remplacé au déploiement).
    /// </summary>
    public static bool SameContent(string source, string local, Func<byte[], byte[]>? expected = null)
    {
        var a = new FileInfo(source);
        var b = new FileInfo(local);
        if (!b.Exists) return false;
        if (expected is null && a.Length != b.Length) return false;
        if (expected is not null) return expected(File.ReadAllBytes(source)).AsSpan().SequenceEqual(File.ReadAllBytes(local));
        const int size = 1024 * 1024;
        using var fa = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1, FileOptions.SequentialScan);
        using var fb = new FileStream(local, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1, FileOptions.SequentialScan);
        var ba = new byte[size];
        var bb = new byte[size];
        while (true)
        {
            var ra = fa.ReadAtLeast(ba, size, throwOnEndOfStream: false);
            var rb = fb.ReadAtLeast(bb, size, throwOnEndOfStream: false);
            if (ra != rb || !ba.AsSpan(0, ra).SequenceEqual(bb.AsSpan(0, rb))) return false;
            if (ra < size) return true;
        }
    }

    /// <summary>
    /// Compare le contenu d'un dossier source avec sa copie locale.
    /// byContent = true : octet par octet (petits dossiers : configs). false : taille + date de modification
    /// (le déploiement conserve la date d'origine) — rapide, sans relire tout le drive.
    /// </summary>
    public static Comparison Compare(string source, string local, bool byContent,
        Func<string, Func<byte[], byte[]>?>? expectedFor = null, CancellationToken ct = default, Action<string>? progress = null)
    {
        if (string.IsNullOrWhiteSpace(source) || !Directory.Exists(source)) throw new DirectoryNotFoundException($"Dossier source introuvable : {source}");
        if (string.IsNullOrWhiteSpace(local) || !Directory.Exists(local)) throw new DirectoryNotFoundException($"Dossier local introuvable : {local}");
        var src = Path.GetFullPath(source);
        var dst = Path.GetFullPath(local);
        var result = new Comparison();
        var files = Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories).ToList();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < files.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var rel = Path.GetRelativePath(src, files[i]);
            seen.Add(rel);
            progress?.Invoke($"Comparaison {i + 1}/{files.Count} — {Path.GetFileName(rel)}");
            var target = Path.Combine(dst, rel);
            if (!File.Exists(target)) { result.Missing.Add(rel); continue; }
            var transform = expectedFor?.Invoke(rel);
            bool same;
            if (byContent || transform is not null) same = SameContent(files[i], target, transform);
            else
            {
                var a = new FileInfo(files[i]);
                var b = new FileInfo(target);
                same = a.Length == b.Length && Math.Abs((a.LastWriteTimeUtc - b.LastWriteTimeUtc).TotalSeconds) <= 2;
            }
            if (!same) result.Different.Add(rel);
            result.Compared++;
        }
        foreach (var f in Directory.EnumerateFiles(dst, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(dst, f);
            if (!seen.Contains(rel)) result.Extra.Add(rel);
        }
        return result;
    }
}
