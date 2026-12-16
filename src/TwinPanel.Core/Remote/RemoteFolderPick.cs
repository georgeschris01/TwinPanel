// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
namespace TwinPanel.Core.Remote;

/// <summary>
/// Logique de la fenêtre de choix d'un dossier sur un serveur (bouton « … » des cases de chemin) :
/// dossier de départ, morceaux cliquables du chemin, nom d'un nouveau dossier.
/// </summary>
public static class RemoteFolderPick
{
    /// <summary>Un morceau cliquable du chemin : le serveur (« / »), puis chaque dossier.</summary>
    public sealed record Segment(string Label, string Path);

    /// <summary>
    /// Dossiers à essayer pour ouvrir la fenêtre : celui écrit, puis ses parents jusqu'à « / »
    /// (une destination pas encore créée s'ouvre sur le dossier qui la contiendra).
    /// </summary>
    public static IReadOnlyList<string> StartCandidates(string path)
    {
        var list = new List<string>();
        for (string? p = RemotePath.Normalize(path); p is not null; p = RemotePath.Parent(p)) list.Add(p);
        return list;
    }

    public static IReadOnlyList<Segment> Segments(string session, string path)
    {
        var list = new List<Segment> { new(session, "/") };
        var current = "/";
        foreach (var part in RemotePath.Normalize(path).Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            current = RemotePath.Combine(current, part);
            list.Add(new Segment(part, current));
        }
        return list;
    }

    /// <summary>Sous-dossiers à montrer : noms sûrs seulement, sans doublon, dans l'ordre alphabétique.</summary>
    public static IReadOnlyList<string> Folders(IEnumerable<string> names) =>
        [.. names.Where(RemotePath.IsSafeName).Distinct(StringComparer.Ordinal)
            .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ThenBy(n => n, StringComparer.Ordinal)];

    /// <summary>Problème du nom d'un nouveau dossier (message à afficher) ; null s'il convient.</summary>
    public static string? CheckNewName(string? name, IEnumerable<string> existing)
    {
        var n = (name ?? string.Empty).Trim();
        if (n.Length == 0) return L.T("Écris un nom de dossier.");
        if (!RemotePath.IsSafeName(n) || n.Contains('\\')) return L.T("Ce nom n'est pas valable : pas de « / » ni de « \\ », ni « . » ou « .. » seuls.");
        if (existing.Contains(n, StringComparer.Ordinal)) return L.F("Un dossier « {0} » existe déjà ici.", n);
        return null;
    }
}
