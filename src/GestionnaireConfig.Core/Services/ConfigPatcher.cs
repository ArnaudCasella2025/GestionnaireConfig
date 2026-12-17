using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GestionnaireConfig.Core.Services;

/// <summary>
/// Modifie la valeur d'un champ dans un fichier JSON en conservant tout le reste du fichier à l'identique
/// (indentation, ordre, commentaires, encodage).
/// </summary>
public static class ConfigPatcher
{
    public const string GlobalConfigFileName = "config.global.json";
    public const string PackageVersionField = "PackageVersion";

    /// <summary>Remplace la valeur de <paramref name="field"/> ; renvoie le nombre d'occurrences modifiées (0 = champ absent).</summary>
    public static int SetField(string file, string field, string value)
    {
        var bytes = File.ReadAllBytes(file);
        var hasBom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        var text = new UTF8Encoding(false).GetString(bytes, hasBom ? 3 : 0, bytes.Length - (hasBom ? 3 : 0));

        var (patched, count) = PatchText(text, field, value);
        if (count == 0) return 0;

        // Contrôle : le résultat doit rester un JSON lisible, sinon on ne touche pas au fichier.
        try
        {
            using var _ = JsonDocument.Parse(patched, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"{Path.GetFileName(file)} : JSON illisible après modification ({ex.Message}), fichier laissé intact.");
        }

        var output = new UTF8Encoding(false).GetBytes(patched);
        File.WriteAllBytes(file, hasBom ? [0xEF, 0xBB, 0xBF, .. output] : output);
        return count;
    }

    /// <summary>Remplace la valeur du champ dans un texte JSON (sans rien changer d'autre) ; renvoie le texte et le nombre de remplacements.</summary>
    public static (string Text, int Count) PatchText(string text, string field, string value)
    {
        var pattern = new Regex("(\"" + Regex.Escape(field) + "\"\\s*:\\s*)(\"(?:[^\"\\\\]|\\\\.)*\"|-?\\d[\\d.eE+-]*|null|true|false)");
        var count = 0;
        var newValue = JsonSerializer.Serialize(value); // chaîne JSON correctement échappée
        var patched = pattern.Replace(text, m => { count++; return m.Groups[1].Value + newValue; });
        return (patched, count);
    }

    /// <summary>Contenu attendu d'un config.global.json une fois déployé (PackageVersion remplacé), à partir des octets sources.</summary>
    public static byte[] ExpectedGlobalConfig(byte[] source, string buildVersion)
    {
        var hasBom = source.Length >= 3 && source[0] == 0xEF && source[1] == 0xBB && source[2] == 0xBF;
        var text = new UTF8Encoding(false).GetString(source, hasBom ? 3 : 0, source.Length - (hasBom ? 3 : 0));
        var (patched, count) = PatchText(text, PackageVersionField, buildVersion);
        if (count == 0) return source;
        var output = new UTF8Encoding(false).GetBytes(patched);
        return hasBom ? [0xEF, 0xBB, 0xBF, .. output] : output;
    }

    /// <summary>config.global.json à la racine du dossier, sinon dans ses sous-dossiers.</summary>
    public static List<string> FindGlobalConfigs(string folder)
    {
        var root = Path.Combine(folder, GlobalConfigFileName);
        if (File.Exists(root)) return [root];
        return Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, GlobalConfigFileName, SearchOption.AllDirectories).ToList()
            : [];
    }
}
