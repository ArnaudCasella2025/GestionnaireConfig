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
    public static int CopyDirectoryContents(string source, string target, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(source)) throw new InvalidOperationException("Aucun dossier source défini.");
        if (!Directory.Exists(source)) throw new DirectoryNotFoundException($"Dossier source introuvable : {source}");
        if (string.IsNullOrWhiteSpace(target)) throw new InvalidOperationException("Dossier cible non configuré.");
        var src = Path.GetFullPath(source);
        var dst = Path.GetFullPath(target);
        if (IsSameOrInside(dst, src))
            throw new InvalidOperationException("Le dossier cible ne peut pas être (dans) le dossier source.");

        Directory.CreateDirectory(dst);
        var count = 0;
        foreach (var dir in Directory.EnumerateDirectories(src, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(dst, Path.GetRelativePath(src, dir)));
        foreach (var file in Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories))
        {
            ct.ThrowIfCancellationRequested();
            var dest = Path.Combine(dst, Path.GetRelativePath(src, file));
            if (File.Exists(dest)) File.SetAttributes(dest, FileAttributes.Normal);
            File.Copy(file, dest, overwrite: true);
            count++;
        }
        return count;
    }

    /// <summary>
    /// Vide le contenu d'un dossier (le dossier lui-même est conservé / créé).
    /// Refuse les chemins dangereux (vide, racine de lecteur, dossiers système/profil).
    /// </summary>
    public static void ClearDirectory(string folder)
    {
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
