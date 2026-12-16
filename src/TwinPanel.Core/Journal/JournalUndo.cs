// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
namespace TwinPanel.Core.Journal;

/// <summary>Ce qu'on sait d'un élément pour décider si on peut l'annuler.</summary>
public readonly record struct JournalItemInfo(bool IsDirectory, long Size);

/// <summary>
/// L'endroit où se fait une annulation : le PC, ou un serveur ouvert. Chemins tels qu'affichés dans un panneau.
/// Aucune méthode n'écrase un élément existant.
/// </summary>
public interface IJournalPlace
{
    /// <summary>Comparaison des chemins (Windows : sans tenir compte des majuscules).</summary>
    StringComparer Paths { get; }
    /// <summary>Null : l'élément n'existe pas.</summary>
    Task<JournalItemInfo?> StatAsync(string path, CancellationToken ct);
    Task<bool> IsEmptyFolderAsync(string path, CancellationToken ct);
    /// <summary>Déplace sans rien écraser (le dossier d'arrivée est recréé s'il a disparu).</summary>
    Task MoveAsync(string from, string to, CancellationToken ct);
    /// <summary>Supprime un fichier, ou un dossier vide.</summary>
    Task DeleteAsync(string path, bool folder, CancellationToken ct);
}

/// <param name="Restored">Éléments remis en place (ou créations retirées).</param>
/// <param name="Problems">Ce qui n'a pas pu être annulé, en clair.</param>
public sealed record UndoReport(IReadOnlyList<string> Restored, IReadOnlyList<string> Problems);

/// <summary>
/// Annulation d'une opération du journal. Prudente : un élément n'est remis en place que s'il est toujours là où l'opération
/// l'a mis et que sa place d'origine est libre ; un dossier créé n'est retiré que s'il est vide, un fichier créé que s'il est vide.
/// </summary>
public static class JournalUndo
{
    public static async Task<UndoReport> UndoAsync(JournalEntry entry, IJournalPlace place, CancellationToken ct = default)
    {
        if (!entry.CanUndo) return new UndoReport([], [L.T("Cette opération ne peut pas être annulée.")]);
        return entry.Kind switch
        {
            JournalKind.CreateFolder or JournalKind.CreateFile => await RemoveCreatedAsync(entry, place, ct).ConfigureAwait(false),
            _ => await MoveBackAsync(entry.Moves, place, ct).ConfigureAwait(false),
        };
    }

    private static async Task<UndoReport> RemoveCreatedAsync(JournalEntry entry, IJournalPlace place, CancellationToken ct)
    {
        var path = entry.Items[0];
        bool folder = entry.Kind == JournalKind.CreateFolder;
        var info = await place.StatAsync(path, ct).ConfigureAwait(false);
        if (info is null || info.Value.IsDirectory != folder)
            return new UndoReport([], [L.F("« {0} » n'existe plus.", NameOf(path))]);
        if (folder && !await place.IsEmptyFolderAsync(path, ct).ConfigureAwait(false))
            return new UndoReport([], [L.F("Le dossier « {0} » n'est plus vide : il n'a pas été supprimé.", NameOf(path))]);
        if (!folder && info.Value.Size > 0)
            return new UndoReport([], [L.F("Le fichier « {0} » a été modifié depuis : il n'a pas été supprimé.", NameOf(path))]);
        try
        {
            await place.DeleteAsync(path, folder, ct).ConfigureAwait(false);
            return new UndoReport([path], []);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FileOperationException)
        {
            return new UndoReport([], [L.F("« {0} » : {1}", NameOf(path), ex.Message)]);
        }
    }

    private static async Task<UndoReport> MoveBackAsync(IReadOnlyList<JournalMove> moves, IJournalPlace place, CancellationToken ct)
    {
        var problems = new List<string>();
        var restored = new List<string>();

        // 1. Chaque élément doit être encore à son arrivée.
        var ready = new List<JournalMove>();
        foreach (var m in moves)
        {
            ct.ThrowIfCancellationRequested();
            if (await place.StatAsync(m.To, ct).ConfigureAwait(false) is null)
                problems.Add(L.F("« {0} » n'est plus à {1}.", NameOf(m.To), m.To));
            else ready.Add(m);
        }

        // 2. Sa place d'origine doit être libre, ou occupée par un autre élément qu'on remet aussi en place (noms échangés).
        var occupied = new Dictionary<JournalMove, bool>();
        foreach (var m in ready) occupied[m] = await place.StatAsync(m.From, ct).ConfigureAwait(false) is not null;
        bool changed = true;
        while (changed)
        {
            changed = false;
            var leaving = new HashSet<string>(ready.Select(m => m.To), place.Paths);
            foreach (var m in ready.ToList())
            {
                if (!occupied[m] || leaving.Contains(m.From)) continue;
                problems.Add(L.F("« {0} » : son ancien emplacement est de nouveau occupé ({1}).", NameOf(m.To), m.From));
                ready.Remove(m);
                changed = true;
            }
        }
        if (ready.Count == 0) return new UndoReport(restored, problems);

        var targets = new HashSet<string>(ready.Select(m => m.To), place.Paths);
        if (!ready.Any(m => targets.Contains(m.From)))
        {
            // Cas courant : remise en place directe, dans l'ordre inverse.
            foreach (var m in Enumerable.Reverse(ready))
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    await place.MoveAsync(m.To, m.From, ct).ConfigureAwait(false);
                    restored.Add(m.From);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FileOperationException)
                {
                    problems.Add(L.F("« {0} » : {1}", NameOf(m.To), ex.Message));
                }
            }
            return new UndoReport(restored, problems);
        }

        // Noms échangés (a → b et b → a) ou changement de majuscules : en deux temps, par des noms provisoires.
        var parked = new List<(JournalMove Move, string Temp)>();
        try
        {
            foreach (var m in ready)
            {
                ct.ThrowIfCancellationRequested();
                var temp = m.To + ".twinpanel-undo-" + Guid.NewGuid().ToString("N")[..8];
                await place.MoveAsync(m.To, temp, ct).ConfigureAwait(false);
                parked.Add((m, temp));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FileOperationException or OperationCanceledException)
        {
            // Rien n'est encore à moitié fait : on remet les noms d'arrivée.
            foreach (var (m, temp) in Enumerable.Reverse(parked))
                try { await place.MoveAsync(temp, m.To, CancellationToken.None).ConfigureAwait(false); }
                catch (Exception again) when (again is IOException or UnauthorizedAccessException or FileOperationException) { problems.Add(L.F("« {0} » est resté sous le nom provisoire {1}.", NameOf(m.To), temp)); }
            if (ex is OperationCanceledException) throw;
            problems.Add(ex.Message);
            return new UndoReport(restored, problems);
        }
        foreach (var (m, temp) in parked)
        {
            try
            {
                await place.MoveAsync(temp, m.From, CancellationToken.None).ConfigureAwait(false);
                restored.Add(m.From);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FileOperationException)
            {
                problems.Add(L.F("« {0} » est resté sous le nom provisoire {1} : {2}", NameOf(m.To), temp, ex.Message));
            }
        }
        return new UndoReport(restored, problems);
    }

    /// <summary>Dernier morceau d'un chemin du PC (« \ ») ou d'un serveur (« / »).</summary>
    public static string NameOf(string path)
    {
        var trimmed = path.TrimEnd('/', '\\');
        int cut = Math.Max(trimmed.LastIndexOf('/'), trimmed.LastIndexOf('\\'));
        return cut < 0 ? trimmed : trimmed[(cut + 1)..];
    }

    /// <summary>Dossier qui contient un chemin du PC ou d'un serveur (« sftp://nom/a/b » → « sftp://nom/a »).</summary>
    public static string ParentOf(string path)
    {
        if (Remote.PanelRemotePath.TryParse(path, out var p)) return p.WithPath(Remote.RemotePath.Parent(p.Path) ?? "/").ToString();
        return Path.GetDirectoryName(path) is { Length: > 0 } dir ? dir : path;
    }
}

/// <summary>Annulation sur le disque du PC.</summary>
public sealed class LocalJournalPlace : IJournalPlace
{
    public StringComparer Paths { get; } = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    public Task<JournalItemInfo?> StatAsync(string path, CancellationToken ct)
    {
        JournalItemInfo? info = File.Exists(path) ? new JournalItemInfo(false, new FileInfo(path).Length)
            : Directory.Exists(path) ? new JournalItemInfo(true, 0)
            : null;
        return Task.FromResult(info);
    }

    public Task<bool> IsEmptyFolderAsync(string path, CancellationToken ct) =>
        Task.FromResult(!Directory.EnumerateFileSystemEntries(path).Any());

    public async Task MoveAsync(string from, string to, CancellationToken ct)
    {
        if (File.Exists(to) || Directory.Exists(to)) throw new FileOperationException(L.F("« {0} » existe déjà.", to));
        var parent = Path.GetDirectoryName(to)!;
        Directory.CreateDirectory(parent);
        bool sameDisk = string.Equals(Path.GetPathRoot(Path.GetFullPath(from)), Path.GetPathRoot(Path.GetFullPath(to)), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        if (sameDisk)
        {
            if (Directory.Exists(from)) Directory.Move(from, to);
            else File.Move(from, to);
            return;
        }
        // Autre disque : copie puis suppression, avec les contrôles habituels (même nom des deux côtés).
        if (!string.Equals(Path.GetFileName(from), Path.GetFileName(to), StringComparison.Ordinal))
            throw new FileOperationException(L.F("Impossible de remettre « {0} » sur un autre disque sous un autre nom.", Path.GetFileName(from)));
        await FileOperations.MoveAsync([from], parent, ConflictPolicy.Skip, ct: ct).ConfigureAwait(false);
    }

    public Task DeleteAsync(string path, bool folder, CancellationToken ct)
    {
        if (folder) Directory.Delete(path, recursive: false);
        else File.Delete(path);
        return Task.CompletedTask;
    }
}
