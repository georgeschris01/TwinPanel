// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
namespace TwinPanel.Core.Navigation;

/// <summary>
/// Complétion d'un chemin par Tab, comme dans un terminal : « D:\pro » + Tab → « D:\projets\ ».
/// Plusieurs dossiers possibles : Tab passe au suivant, Maj+Tab revient au précédent.
/// Une seule possibilité : le Tab suivant continue dans ce dossier. Rien à compléter : null (Tab garde son rôle habituel).
/// Seuls les dossiers sont proposés. Une instance par champ : elle se souvient du tour en cours.
/// </summary>
public sealed class PathCompletion
{
    private List<string> _choices = [];
    private int _index;
    private string? _last;

    /// <summary>
    /// Texte suivant pour ce champ, ou null s'il n'y a rien à compléter.
    /// <paramref name="listFolders"/> rend les noms des sous-dossiers d'un dossier (vide s'il est illisible).
    /// </summary>
    public async Task<string?> NextAsync(string text, bool backward, Func<string, CancellationToken, Task<IReadOnlyList<string>>> listFolders, CancellationToken ct = default)
    {
        // Tab de nouveau, texte inchangé : possibilité suivante (ou précédente).
        if (_last is not null && text == _last && _choices.Count > 1)
        {
            _index = (_index + (backward ? _choices.Count - 1 : 1)) % _choices.Count;
            return _last = _choices[_index];
        }
        Reset();
        if (backward || Split(text) is not var (folder, prefix, _)) return null;

        IReadOnlyList<string> names;
        try { names = await listFolders(folder, ct).ConfigureAwait(false); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; }

        var found = Matching(names, prefix);
        if (found.Count == 0) return null;
        char sep = Separator(text);
        _choices = [.. found.Select(n => folder + n + sep)];
        _index = 0;
        var result = _choices[0];
        // Une seule possibilité : pas de tour ; le prochain Tab regardera dans ce dossier.
        _last = _choices.Count > 1 ? result : null;
        return result;
    }

    /// <summary>On a tapé autre chose : le prochain Tab recommence une complétion.</summary>
    public void Reset()
    {
        _choices = [];
        _index = 0;
        _last = null;
    }

    /// <summary>« D:\pro » → (« D:\ », « pro ») ; sans séparateur (nom seul, texte vide) : rien à compléter.</summary>
    public static (string Folder, string Prefix, char Separator)? Split(string text)
    {
        int cut = text.LastIndexOfAny(['\\', '/']);
        if (cut < 0) return null;
        return (text[..(cut + 1)], text[(cut + 1)..], text[cut]);
    }

    /// <summary>Séparateur déjà utilisé dans le texte (« / » pour un serveur ou Linux).</summary>
    private static char Separator(string text) => text[text.LastIndexOfAny(['\\', '/'])];

    /// <summary>Noms qui commencent par ce qui est tapé, triés ; Linux : majuscules respectées d'abord, sinon ignorées.</summary>
    public static List<string> Matching(IEnumerable<string> names, string prefix)
    {
        var all = names.Where(n => n.Length > 0 && n != "." && n != "..").Distinct().ToList();
        var found = all.Where(n => n.StartsWith(prefix, PathText.Comparison)).ToList();
        if (found.Count == 0 && PathText.Comparison == StringComparison.Ordinal)
            found = [.. all.Where(n => n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))];
        found.Sort(StringComparer.CurrentCultureIgnoreCase);
        return found;
    }

    /// <summary>Sous-dossiers d'un dossier du PC (cachés compris : ils servent aussi de destination) ; vide s'il est illisible.</summary>
    public static IReadOnlyList<string> LocalFolders(string folder)
    {
        try
        {
            var expanded = Environment.ExpandEnvironmentVariables(folder);
            if (!Path.IsPathRooted(expanded) || !Directory.Exists(expanded)) return [];
            return [.. Directory.EnumerateDirectories(expanded).Select(Path.GetFileName).OfType<string>()];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException) { return []; }
    }
}
