namespace GestionnaireConfig.Core.Services;

public static class FileOperations
{
    /// <summary>Copie un fichier dans un dossier (créé si besoin). Retourne le chemin de destination.</summary>
    public static string CopyFileToFolder(string sourceFile, string targetFolder, string? targetFileName = null)
    {
        if (string.IsNullOrWhiteSpace(sourceFile)) throw new InvalidOperationException("Aucun fichier source défini.");
        if (Directory.Exists(sourceFile))
            throw new InvalidOperationException($"Ce chemin est un dossier, pas un fichier : {sourceFile}. Sélectionnez le fichier lui-même (bouton …).");
        if (!File.Exists(sourceFile)) throw new FileNotFoundException($"Fichier source introuvable : {sourceFile}");
        if (string.IsNullOrWhiteSpace(targetFolder)) throw new InvalidOperationException("Dossier cible non configuré.");
        Directory.CreateDirectory(targetFolder);
        var name = string.IsNullOrWhiteSpace(targetFileName) ? Path.GetFileName(sourceFile) : targetFileName.Trim();
        var dest = Path.Combine(targetFolder, name);
        File.Copy(sourceFile, dest, overwrite: true);
        return dest;
    }

    /// <summary>Copie récursivement le contenu de source dans target (écrase les fichiers existants).</summary>
    /// <param name="progress">Appelé régulièrement avec un texte d'avancement (%, fichiers, Mo, fichier courant).</param>
    public static int CopyDirectoryContents(string source, string target, CancellationToken ct = default, Action<string>? progress = null)
    {
        if (string.IsNullOrWhiteSpace(source)) throw new InvalidOperationException("Aucun dossier source défini.");
        if (!Directory.Exists(source)) throw new DirectoryNotFoundException($"Dossier source introuvable : {source}");
        if (string.IsNullOrWhiteSpace(target)) throw new InvalidOperationException("Dossier cible non configuré.");
        var src = Path.GetFullPath(source);
        var dst = Path.GetFullPath(target);
        if (IsSameOrInside(dst, src))
            throw new InvalidOperationException("Le dossier cible ne peut pas être (dans) le dossier source.");

        // 1) Inventaire (permet d'afficher un pourcentage)
        progress?.Invoke("Analyse du dossier source…");
        var files = new List<FileInfo>();
        foreach (var f in new DirectoryInfo(src).EnumerateFiles("*", SearchOption.AllDirectories))
        {
            ct.ThrowIfCancellationRequested();
            files.Add(f);
            if (files.Count % 200 == 0) progress?.Invoke($"Analyse du dossier source… {files.Count} fichier(s) trouvé(s)");
        }
        long totalBytes = files.Sum(f => f.Length), doneBytes = 0;

        // 2) Copie, par blocs pour suivre aussi les gros fichiers
        Directory.CreateDirectory(dst);
        foreach (var dir in Directory.EnumerateDirectories(src, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(dst, Path.GetRelativePath(src, dir)));
        var buffer = new byte[1024 * 1024];
        var count = 0;
        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            var dest = Path.Combine(dst, Path.GetRelativePath(src, file.FullName));
            if (File.Exists(dest)) File.SetAttributes(dest, FileAttributes.Normal);
            using (var input = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan))
            using (var output = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.None, 1))
            {
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    output.Write(buffer, 0, read);
                    doneBytes += read;
                    progress?.Invoke(Describe(count, files.Count, doneBytes, totalBytes, file.Name));
                }
            }
            File.SetLastWriteTimeUtc(dest, file.LastWriteTimeUtc);
            count++;
            progress?.Invoke(Describe(count, files.Count, doneBytes, totalBytes, file.Name));
        }
        return count;
    }

    private static string Describe(int done, int total, long doneBytes, long totalBytes, string current)
    {
        var pct = totalBytes > 0 ? doneBytes * 100 / totalBytes : (total > 0 ? done * 100L / total : 100);
        return $"Copie {pct} % — {done}/{total} fichier(s), {Mb(doneBytes)} / {Mb(totalBytes)} Mo — {current}";
    }

    private static string Mb(long bytes) => (bytes / 1048576.0).ToString(bytes < 10 * 1048576 ? "0.0" : "0");

    /// <summary>
    /// Vide le contenu d'un dossier (le dossier lui-même est conservé / créé).
    /// Refuse les chemins dangereux (vide, racine de lecteur, dossiers système/profil).
    /// </summary>
    public static void ClearDirectory(string folder, Action<string>? progress = null)
    {
        progress?.Invoke($"Vidage de {folder}…");
        EnsureSafeToClear(folder);
        var full = Path.GetFullPath(folder);
        if (!Directory.Exists(full)) { Directory.CreateDirectory(full); return; }
        foreach (var file in Directory.EnumerateFiles(full))
        {
            File.SetAttributes(file, FileAttributes.Normal);
            File.Delete(file);
        }
        foreach (var dir in Directory.EnumerateDirectories(full))
        {
            foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                File.SetAttributes(f, FileAttributes.Normal);
            Directory.Delete(dir, recursive: true);
        }
    }

    public static void EnsureSafeToClear(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) throw new InvalidOperationException("Dossier cible non configuré.");
        if (!Path.IsPathFullyQualified(folder)) throw new InvalidOperationException($"Le dossier cible doit être un chemin absolu : {folder}");
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        var root = Path.TrimEndingDirectorySeparator(Path.GetPathRoot(full) ?? "");
        if (string.Equals(full, root, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Refus de vider la racine d'un lecteur : {folder}");

        var forbidden = new[]
        {
            Environment.SpecialFolder.Windows, Environment.SpecialFolder.System, Environment.SpecialFolder.ProgramFiles,
            Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.Desktop,
            Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolder.CommonApplicationData
        }.Select(Environment.GetFolderPath).Where(p => !string.IsNullOrEmpty(p))
         .Select(p => Path.TrimEndingDirectorySeparator(Path.GetFullPath(p)));
        if (forbidden.Any(p => string.Equals(p, full, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"Refus de vider un dossier système : {folder}");
    }

    public static bool IsSameOrInside(string path, string parent)
    {
        var p = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)) + Path.DirectorySeparatorChar;
        var r = Path.TrimEndingDirectorySeparator(Path.GetFullPath(parent)) + Path.DirectorySeparatorChar;
        return p.StartsWith(r, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }
}
