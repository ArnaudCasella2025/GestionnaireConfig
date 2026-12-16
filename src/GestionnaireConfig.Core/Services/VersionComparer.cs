using GestionnaireConfig.Core.Models;

namespace GestionnaireConfig.Core.Services;

/// <summary>
/// Compare des numéros de version "1.10.2", "v2.0-rc1"... segment par segment :
/// numériquement si les deux segments sont des nombres, sinon alphabétiquement.
/// Les segments manquants valent 0 (1.2 == 1.2.0).
/// </summary>
public sealed class VersionComparer : IComparer<string?>
{
    public static readonly VersionComparer Instance = new();
    private static readonly char[] Separators = { '.', '-', '_', '+', ' ' };

    public int Compare(string? x, string? y)
    {
        var a = Split(x);
        var b = Split(y);
        var n = Math.Max(a.Length, b.Length);
        for (var i = 0; i < n; i++)
        {
            var sa = i < a.Length ? a[i] : "0";
            var sb = i < b.Length ? b[i] : "0";
            int c;
            if (long.TryParse(sa, out var na) && long.TryParse(sb, out var nb))
                c = na.CompareTo(nb);
            else if (long.TryParse(sa, out _))
                c = 1;   // 1.0.0 > 1.0.0-rc : un nombre l'emporte sur un suffixe texte
            else if (long.TryParse(sb, out _))
                c = -1;
            else
                c = string.Compare(sa, sb, StringComparison.OrdinalIgnoreCase);
            if (c != 0) return c;
        }
        return 0;
    }

    private static string[] Split(string? v)
    {
        v = (v ?? "").Trim();
        if (v.Length > 1 && (v[0] == 'v' || v[0] == 'V') && char.IsDigit(v[1])) v = v[1..];
        return v.Split(Separators, StringSplitOptions.RemoveEmptyEntries);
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
