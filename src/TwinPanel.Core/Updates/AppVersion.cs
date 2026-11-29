// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
namespace TwinPanel.Core.Updates;

/// <summary>Numéro de version : « 0.8.12 », « 0.1.14-beta » (une version avec suffixe passe avant la même sans suffixe).</summary>
public sealed record AppVersion(Version Number, string Suffix) : IComparable<AppVersion>
{
    public static bool TryParse(string? text, out AppVersion version)
    {
        version = new AppVersion(new Version(0, 0, 0), string.Empty);
        if (text is null) return false;
        var parts = text.Split('+')[0].Split('-', 2); // ce qui suit « + » est la référence du commit
        // « Version » accepte les espaces et les signes : on veut seulement trois nombres.
        if (parts[0].Count(c => c == '.') != 2 || !parts[0].All(c => c == '.' || char.IsAsciiDigit(c)) || !Version.TryParse(parts[0], out var n)) return false;
        version = new AppVersion(n, parts.Length > 1 ? parts[1] : string.Empty);
        return true;
    }

    public int CompareTo(AppVersion? other)
    {
        if (other is null) return 1;
        int c = Number.CompareTo(other.Number);
        if (c != 0) return c;
        if (Suffix.Length == 0 || other.Suffix.Length == 0) return (Suffix.Length == 0).CompareTo(other.Suffix.Length == 0);
        return string.CompareOrdinal(Suffix, other.Suffix);
    }

    public override string ToString() => Suffix.Length == 0 ? Number.ToString() : $"{Number}-{Suffix}";
}
