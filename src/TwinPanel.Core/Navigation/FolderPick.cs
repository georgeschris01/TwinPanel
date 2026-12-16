// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
namespace TwinPanel.Core.Navigation;

/// <summary>
/// Logique de la fenêtre de choix d'un dossier sur le PC (bouton « … » des cases de chemin) :
/// endroits de la colonne de gauche, morceaux cliquables du chemin, sous-dossiers, nom d'un nouveau dossier.
/// Les serveurs ont la leur : <see cref="Remote.RemoteFolderPick"/>.
/// </summary>
public static class FolderPick
{
    public enum PlaceKind { Favorite, Folder, Drive, Server }

    /// <summary>Un endroit de la colonne de gauche. Server : Path est l'identifiant de la fiche de connexion.</summary>
    public sealed record Place(PlaceKind Kind, string Label, string Path);

    /// <summary>Un sous-dossier : caché ou système (montré plus pâle), comme dans les panneaux.</summary>
    public sealed record Folder(string Name, bool Hidden);

    public sealed record Segment(string Label, string Path);

    /// <summary>
    /// Dossiers habituels qui existent. Windows : Bureau, Documents, Téléchargements, Images.
    /// Linux (choix C2) : seulement le dossier personnel, les disques viennent de <see cref="Drives"/>.
    /// </summary>
    public static IReadOnlyList<Place> StandardFolders(Func<string, bool>? exists = null)
    {
        exists ??= Directory.Exists;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var list = new List<Place>();
        if (OperatingSystem.IsWindows())
        {
            Add(L.T("Bureau"), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            Add(L.T("Documents"), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
            Add(L.T("Téléchargements"), home.Length > 0 ? System.IO.Path.Combine(home, "Downloads") : string.Empty);
            Add(L.T("Images"), Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
        }
        else Add(L.T("Dossier personnel"), home);
        return list;

        void Add(string label, string path)
        {
            if (path.Length > 0 && exists(path) && !list.Any(p => string.Equals(p.Path, path, PathText.Comparison)))
                list.Add(new Place(PlaceKind.Folder, label, path));
        }
    }

    /// <summary>
    /// Disques du PC. Windows : « C:  Système » (nom du volume s'il en a un). Linux (choix C2) : les disques montés,
    /// sans la racine « / » (le dossier personnel la remplace).
    /// </summary>
    public static IReadOnlyList<Place> Drives(IEnumerable<(string Mount, string Label)> drives) =>
        [.. drives.Where(d => OperatingSystem.IsWindows() || d.Mount != "/").Select(d => new Place(PlaceKind.Drive, DriveLabel(d.Mount, d.Label), d.Mount))];

    public static string DriveLabel(string mount, string label)
    {
        var name = OperatingSystem.IsWindows() ? mount.TrimEnd('\\', '/') : LocalDisks.ShortName(mount);
        return string.IsNullOrWhiteSpace(label) || label == name ? name : $"{name}  {label.Trim()}";
    }

    /// <summary>Favoris enregistrés (sur le PC ou sur un serveur), dans leur ordre.</summary>
    public static IReadOnlyList<Place> Favorites(IEnumerable<(string Name, string Path)> favorites) =>
        [.. favorites.Where(f => f.Path.Trim().Length > 0)
            .Select(f => new Place(PlaceKind.Favorite, f.Name.Trim().Length > 0 ? f.Name.Trim() : f.Path.Trim(), f.Path.Trim()))];

    /// <summary>Dossiers à essayer pour ouvrir la fenêtre : celui écrit, puis ses parents (une destination pas encore créée s'ouvre sur son parent).</summary>
    public static IReadOnlyList<string> StartCandidates(string path)
    {
        var list = new List<string>();
        try
        {
            var full = System.IO.Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim().Trim('"')));
            for (string? p = full; !string.IsNullOrEmpty(p); p = System.IO.Path.GetDirectoryName(p)) list.Add(p);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException or System.Security.SecurityException) { }
        return list;
    }

    /// <summary>Morceaux cliquables : la racine (« D: » ou « / »), puis chaque dossier.</summary>
    public static IReadOnlyList<Segment> Segments(string path)
    {
        var root = System.IO.Path.GetPathRoot(path);
        if (string.IsNullOrEmpty(root)) return [];
        var list = new List<Segment> { new(root.Length > 1 ? root.TrimEnd('\\', '/') : root, root) };
        var current = root;
        foreach (var part in path[root.Length..].Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries))
        {
            current = System.IO.Path.Combine(current, part);
            list.Add(new Segment(part, current));
        }
        return list;
    }

    /// <summary>Dossier parent, null à la racine d'un disque.</summary>
    public static string? Parent(string path)
    {
        var root = System.IO.Path.GetPathRoot(path);
        var trimmed = path.TrimEnd('\\', '/');
        if (string.IsNullOrEmpty(root) || trimmed.Length <= root.TrimEnd('\\', '/').Length) return null;
        var parent = System.IO.Path.GetDirectoryName(trimmed);
        return string.IsNullOrEmpty(parent) ? root : parent;
    }

    /// <summary>Sous-dossiers d'un dossier du PC, triés par nom. Dossier illisible : l'erreur remonte (message montré).</summary>
    public static IReadOnlyList<Folder> LocalFolders(string path)
    {
        var dir = new DirectoryInfo(path);
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = 0, RecurseSubdirectories = false };
        return Sort(dir.EnumerateDirectories("*", options).Select(d => new Folder(d.Name,
            (d.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0 || (!OperatingSystem.IsWindows() && d.Name.StartsWith('.')))));
    }

    public static IReadOnlyList<Folder> Sort(IEnumerable<Folder> folders) =>
        [.. folders.OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(f => f.Name, StringComparer.Ordinal)];

    /// <summary>Problème du nom d'un nouveau dossier sur le PC (message à afficher) ; null s'il convient.</summary>
    public static string? CheckNewName(string? name, IEnumerable<string> existing)
    {
        var n = (name ?? string.Empty).Trim();
        if (n.Length == 0) return L.T("Écris un nom de dossier.");
        if (n is "." or ".." || n.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|', '\0']) >= 0 || n.EndsWith('.'))
            return L.T("Ce nom n'est pas valable : pas de / \\ : * ? \" < > |, ni de point à la fin.");
        if (existing.Contains(n, PathText.Comparer)) return L.F("Un dossier « {0} » existe déjà ici.", n);
        return null;
    }
}
