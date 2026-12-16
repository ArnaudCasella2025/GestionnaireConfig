using System.Text.RegularExpressions;
using GestionnaireConfig.Core.Models;

namespace GestionnaireConfig.Core.Services;

/// <summary>
/// Compare des numéros de version selon la convention maison :
///   0.4.0-dev1 &lt; 0.4.0-alpha1 &lt; 0.4.0-beta1 &lt; 0.4.0-rc1 &lt; 0.4.0 (release) &lt; 0.4.0f1 (fix) &lt; 0.4.1
/// - partie numérique comparée segment par segment (0.3.10 &gt; 0.3.9, 1.2 == 1.2.0), « v » initial ignoré ;
/// - suffixe optionnel, avec ou sans séparateur (-, ., _, +) : dev, a/alpha, b/beta, rc (avant la release),
///   f/fix/hotfix (après la release), suivi d'un numéro optionnel (dev = dev0 &lt; dev1 &lt; dev2…).
/// </summary>
public sealed class VersionComparer : IComparer<string?>
{
    public static readonly VersionComparer Instance = new();

    private static readonly Regex Pattern = new(
        @"^[vV]?(?<num>\d+(?:\.\d+)*)[-._+ ]?(?<kind>[A-Za-z]+)?[-._ ]?(?<n>\d+)?(?<rest>.*)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private const int Release = 50;

    /// <summary>Rang du qualificatif : plus petit = plus ancien.</summary>
    private static int Rank(string kind) => kind.ToLowerInvariant() switch
    {
        "" => Release,
        "dev" => 10,
        "a" or "alpha" => 20,
        "b" or "beta" => 30,
        "rc" => 40,
        "f" or "fix" or "hotfix" => 60,
        _ => 35   // qualificatif inconnu : considéré comme pré-release (avant rc)
    };

    public int Compare(string? x, string? y)
    {
        var a = Parse(x);
        var b = Parse(y);

        // Versions non conformes (sans partie numérique) : comparaison texte.
        if (a is null || b is null)
        {
            if (a is null && b is null) return string.Compare(x?.Trim(), y?.Trim(), StringComparison.OrdinalIgnoreCase);
            return a is null ? -1 : 1;
        }

        var n = Math.Max(a.Numbers.Length, b.Numbers.Length);
        for (var i = 0; i < n; i++)
        {
            var c = (i < a.Numbers.Length ? a.Numbers[i] : 0).CompareTo(i < b.Numbers.Length ? b.Numbers[i] : 0);
            if (c != 0) return c;
        }

        var r = Rank(a.Kind).CompareTo(Rank(b.Kind));
        if (r != 0) return r;
        var k = string.Compare(a.Kind, b.Kind, StringComparison.OrdinalIgnoreCase);   // deux qualificatifs inconnus
        if (k != 0 && Rank(a.Kind) == 35) return k;
        var s = a.Number.CompareTo(b.Number);
        if (s != 0) return s;
        return string.Compare(a.Rest, b.Rest, StringComparison.OrdinalIgnoreCase);
    }

    private sealed record Parsed(long[] Numbers, string Kind, long Number, string Rest);

    private static Parsed? Parse(string? v)
    {
        var m = Pattern.Match((v ?? "").Trim());
        if (!m.Success) return null;
        var numbers = m.Groups["num"].Value.Split('.').Select(p => long.TryParse(p, out var x) ? x : 0).ToArray();
        var kind = m.Groups["kind"].Success ? m.Groups["kind"].Value : "";
        var number = m.Groups["n"].Success && long.TryParse(m.Groups["n"].Value, out var nn) ? nn : 0;
        return new Parsed(numbers, kind, number, m.Groups["rest"].Value.Trim());
    }

    public static bool Satisfies(string? version, VersionOperator op, string? reference)
    {
        if (op == VersionOperator.Any) return true;
        var c = Instance.Compare(version, reference);
        return op switch
        {
            VersionOperator.Equal => c == 0,
            VersionOperator.NotEqual => c != 0,
            VersionOperator.GreaterOrEqual => c >= 0,
            VersionOperator.Greater => c > 0,
            VersionOperator.LessOrEqual => c <= 0,
            VersionOperator.Less => c < 0,
            _ => true
        };
    }
}
