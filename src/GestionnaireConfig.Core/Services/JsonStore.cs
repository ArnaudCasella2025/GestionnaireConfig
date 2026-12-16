using System.Text.Json;
using System.Text.Json.Serialization;
using GestionnaireConfig.Core.Models;

namespace GestionnaireConfig.Core.Services;

public static class Json
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        PropertyNameCaseInsensitive = true
    };

    public static T Clone<T>(T value) =>
        JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, Options), Options)!;

    public static T Load<T>(string path) where T : new() =>
        JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options) ?? new T();

    public static void Save<T>(string path, T value)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        // écriture atomique : fichier temporaire puis remplacement
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(value, Options));
        File.Move(tmp, path, overwrite: true);
    }
}

public sealed class SettingsStore
{
    public string AppDataFolder { get; }
    /// <summary>Variable d'environnement permettant de changer le dossier de données (tests, installation portable).</summary>
    public const string DataFolderVariable = "GESTIONNAIRECONFIG_DATA";

    public string SettingsPath => Path.Combine(AppDataFolder, "settings.json");

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    public SettingsStore(string? appDataFolder = null)
    {
        AppDataFolder = appDataFolder
            ?? NullIfEmpty(Environment.GetEnvironmentVariable(DataFolderVariable))
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GestionnaireConfig");
    }

    public AppSettings Load() => File.Exists(SettingsPath) ? Json.Load<AppSettings>(SettingsPath) : new AppSettings();
    public void Save(AppSettings settings) => Json.Save(SettingsPath, settings);

    public string ResolveProfilesFolder(AppSettings settings) =>
        string.IsNullOrWhiteSpace(settings.ProfilesFolder) ? Path.Combine(AppDataFolder, "Profiles") : settings.ProfilesFolder;
}

public sealed class ProfileStore
{
    public string Folder { get; }
    public ProfileStore(string folder) => Folder = folder;

    public IEnumerable<string> ListFiles() =>
        Directory.Exists(Folder) ? Directory.EnumerateFiles(Folder, "*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase) : [];

    public List<(string Path, Profile Profile)> LoadAll()
    {
        var result = new List<(string, Profile)>();
        foreach (var f in ListFiles())
        {
            try { result.Add((f, Json.Load<Profile>(f))); }
            catch { /* fichier illisible : ignoré */ }
        }
        return result.OrderBy(p => p.Item2.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public string PathFor(string profileName) => Path.Combine(Folder, SafeFileName(profileName) + ".json");

    /// <summary>Enregistre le profil ; si oldPath est différent (renommage), l'ancien fichier est supprimé.</summary>
    public string Save(Profile profile, string? oldPath = null)
    {
        var path = PathFor(profile.Name);
        Json.Save(path, profile);
        if (oldPath is not null && File.Exists(oldPath) &&
            !string.Equals(Path.GetFullPath(oldPath), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
            File.Delete(oldPath);
        return path;
    }

    public static string SafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat(new[] { '<', '>', ':', '"', '/', '\\', '|', '?', '*' }).ToHashSet();
        var s = new string((name ?? "").Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        return string.IsNullOrWhiteSpace(s) ? "profil" : s;
    }
}
