using System.Text.RegularExpressions;
using GestionnaireConfig.Core.Models;

namespace GestionnaireConfig.Core.Services;

/// <summary>
/// Compare des numéros de version selon la notation maison :
/// <list type="bullet">
/// <item>segments numériques comparés comme des nombres : 0.3.9 &lt; 0.3.10 &lt; 0.4.0 ;</item>
/// <item>un suffixe se place APRÈS la version nue : 0.4.0 &lt; 0.4.0-dev1, 0.4.0 &lt; 0.4.0f1 ;</item>
/// <item>suffixes comparés alphabétiquement puis par leur numéro : dev1 &lt; dev2 &lt; dev10 &lt; f1 &lt; rc1 ;</item>
/// <item>segments numériques manquants = 0 (1.2 = 1.2.0), préfixe « v » ignoré, casse ignorée.</item>
/// </list>
/// </summary>
public sealed class VersionComparer : IComparer<string?>
{
    public static readonly VersionComparer Instance = new();
    private static readonly Regex Token = new(@"\d+|[A-Za-z]+", RegexOptions.Compiled);

    public int Compare(string? x, string? y)
    {
        var a = Tokens(x);
        var b = Tokens(y);
        var n = Math.Max(a.Count, b.Count);
        for (var i = 0; i < n; i++)
        {
            var ta = i < a.Count ? a[i] : null;
            var tb = i < b.Count ? b[i] : null;
            var na = ta is not null && char.IsDigit(ta[0]);
            var nb = tb is not null && char.IsDigit(tb[0]);
            int c;
            if (ta is null) c = nb ? Num(tb!).CompareTo(0) == 0 ? 0 : -1 : -1;   // manquant : = 0 face à un nombre, avant un suffixe
            else if (tb is null) c = na ? Num(ta).CompareTo(0) == 0 ? 0 : 1 : 1;
            else if (na && nb) c = Num(ta).CompareTo(Num(tb));
            else if (na) c = -1;                                                   // 0.4.0.1 avant 0.4.0-dev1
            else if (nb) c = 1;
            else c = string.Compare(ta, tb, StringComparison.OrdinalIgnoreCase);
            if (c != 0) return c;
        }
        return 0;
    }

    private static decimal Num(string s) => decimal.TryParse(s, out var d) ? d : decimal.MaxValue;

    private static List<string> Tokens(string? v)
    {
        v = (v ?? "").Trim();
        if (v.Length > 1 && (v[0] == 'v' || v[0] == 'V') && char.IsDigit(v[1])) v = v[1..];
        return Token.Matches(v).Select(m => m.Value).ToList();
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
