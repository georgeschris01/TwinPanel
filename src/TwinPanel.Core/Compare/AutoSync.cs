// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TwinPanel.Core.Compare;

/// <summary>Un élément tel qu'il était des deux côtés à la fin de la dernière synchronisation automatique.</summary>
public sealed record SyncSnapshotItem(bool IsDirectory, long LeftSize, DateTime LeftTimeUtc, long RightSize, DateTime RightTimeUtc);

/// <summary>
/// Mémoire d'une synchronisation automatique : ce qui était présent des deux côtés la dernière fois. Elle permet de savoir
/// quel côté a changé depuis (conflit si les deux), et qu'un fichier absent d'un côté y a été supprimé (il n'est pas recréé).
/// </summary>
public sealed class SyncSnapshot
{
    /// <summary>Chemin relatif (séparateur « / ») → état des deux côtés.</summary>
    public Dictionary<string, SyncSnapshotItem> Items { get; set; } = [];
    /// <summary>Problèmes déjà signalés : on ne les redit pas à chaque passage.</summary>
    public List<string> Reported { get; set; } = [];
}

/// <summary>Valeur enregistrée : ne jamais renommer.</summary>
public enum AutoSyncIssueKind
{
    /// <summary>Modifié des deux côtés depuis la dernière fois (ou même date, taille différente) : on n'y touche pas.</summary>
    Conflict,
    /// <summary>Supprimé à gauche, encore présent à droite : la suppression n'est pas reproduite, le fichier n'est pas recréé.</summary>
    DeletedLeft,
    DeletedRight,
}

public sealed record AutoSyncIssue(string RelativePath, AutoSyncIssueKind Kind)
{
    /// <summary>Clé gardée dans <see cref="SyncSnapshot.Reported"/>.</summary>
    public string Key => $"{Kind}|{AutoSyncPlanner.KeyOf(RelativePath)}";

    public string Describe() => Kind switch
    {
        AutoSyncIssueKind.Conflict => L.F("{0} : modifié des deux côtés, laissé tel quel", RelativePath),
        AutoSyncIssueKind.DeletedLeft => L.F("{0} : supprimé à gauche, gardé à droite (rien n'est supprimé automatiquement)", RelativePath),
        _ => L.F("{0} : supprimé à droite, gardé à gauche (rien n'est supprimé automatiquement)", RelativePath),
    };
}

public sealed record AutoSyncPlan(IReadOnlyList<(CompareItem Item, SyncAction Action)> Actions, IReadOnlyList<AutoSyncIssue> Issues);

/// <summary>
/// Décide quoi faire lors d'une synchronisation automatique (choix de Christophe du 15/12/2026) :
/// rien n'est jamais supprimé ; ce qui a été supprimé d'un côté n'est pas recréé ; un fichier modifié des deux côtés
/// n'est pas touché et il est signalé. Sans mémoire (premier passage), on suit la règle de la synchronisation manuelle.
/// </summary>
public static class AutoSyncPlanner
{
    private static readonly StringComparer Keys = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    private const string PartSuffix = ".twinpanel-part";

    public static string KeyOf(string relativePath) => relativePath.Replace('\\', '/');

    /// <summary>Fichier en cours d'écriture par TwinPanel : jamais recopié.</summary>
    private static bool IsPartial(CompareItem i) => i.RelativePath.EndsWith(PartSuffix, StringComparison.OrdinalIgnoreCase);

    public static AutoSyncPlan Plan(IReadOnlyList<CompareItem> items, SyncDirection direction, SyncSnapshot? previous)
    {
        var prev = previous is null ? null : new Dictionary<string, SyncSnapshotItem>(previous.Items, Keys);
        // Dossiers qui existaient des deux côtés la dernière fois (un dossier présent des deux côtés n'est pas dans la liste) :
        // tous les parents des éléments gardés.
        var knownDirs = new HashSet<string>(Keys);
        if (prev is not null)
            foreach (var (key, item) in prev)
            {
                if (item.IsDirectory) knownDirs.Add(key);
                for (int i = key.LastIndexOf('/'); i > 0; i = key.LastIndexOf('/', i - 1)) knownDirs.Add(key[..i]);
            }

        var actions = new List<(CompareItem, SyncAction)>();
        var issues = new List<AutoSyncIssue>();
        var reportedDirs = new List<string>();
        foreach (var item in items)
        {
            if (IsPartial(item)) continue;
            var key = KeyOf(item.RelativePath);
            bool underReported = reportedDirs.Exists(d => key.StartsWith(d + "/", Keys == StringComparer.Ordinal ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase));
            SyncSnapshotItem? before = null;
            prev?.TryGetValue(key, out before);
            bool wasThere = before is not null || (item.IsDirectory && knownDirs.Contains(key));

            SyncAction action = SyncAction.None;
            AutoSyncIssue? issue = null;
            switch (item.State)
            {
                case CompareState.Equal:
                    break;
                case CompareState.LeftOnly:
                    if (wasThere) issue = new AutoSyncIssue(item.RelativePath, AutoSyncIssueKind.DeletedRight);
                    else action = Allowed(SyncAction.CopyToRight, direction);
                    break;
                case CompareState.RightOnly:
                    if (wasThere) issue = new AutoSyncIssue(item.RelativePath, AutoSyncIssueKind.DeletedLeft);
                    else action = Allowed(SyncAction.CopyToLeft, direction);
                    break;
                default:
                    if (item.IsDirectory || item.Left is null || item.Right is null)
                    {
                        issue = new AutoSyncIssue(item.RelativePath, AutoSyncIssueKind.Conflict); // dossier d'un côté, fichier de l'autre
                        break;
                    }
                    if (before is null)
                    {
                        if (item.State == CompareState.Different) issue = new AutoSyncIssue(item.RelativePath, AutoSyncIssueKind.Conflict);
                        else action = item.DefaultAction(direction);
                        break;
                    }
                    bool leftChanged = Changed(item.Left, before.LeftSize, before.LeftTimeUtc);
                    bool rightChanged = Changed(item.Right, before.RightSize, before.RightTimeUtc);
                    if (leftChanged && rightChanged) issue = new AutoSyncIssue(item.RelativePath, AutoSyncIssueKind.Conflict);
                    else if (leftChanged) action = Allowed(SyncAction.CopyToRight, direction);
                    else if (rightChanged) action = Allowed(SyncAction.CopyToLeft, direction);
                    else if (item.State == CompareState.Different) issue = new AutoSyncIssue(item.RelativePath, AutoSyncIssueKind.Conflict);
                    else action = item.DefaultAction(direction);
                    break;
            }
            if (action != SyncAction.None) actions.Add((item, action));
            if (issue is not null && !underReported)
            {
                issues.Add(issue);
                if (item.IsDirectory) reportedDirs.Add(key);
            }
        }
        return new AutoSyncPlan(actions, issues);
    }

    /// <summary>
    /// Mémoire après une synchronisation réussie : les éléments identiques, ceux qui viennent d'être copiés,
    /// et ceux laissés de côté (conflit, suppression) tels qu'ils étaient connus, pour qu'ils le restent.
    /// </summary>
    public static SyncSnapshot NextSnapshot(IReadOnlyList<CompareItem> items, AutoSyncPlan plan, SyncSnapshot? previous)
    {
        var prev = previous is null ? null : new Dictionary<string, SyncSnapshotItem>(previous.Items, Keys);
        var done = new Dictionary<string, SyncAction>(Keys);
        foreach (var (item, action) in plan.Actions) done[KeyOf(item.RelativePath)] = action;
        var next = new SyncSnapshot { Items = new Dictionary<string, SyncSnapshotItem>(Keys) };
        foreach (var item in items)
        {
            if (IsPartial(item)) continue;
            var key = KeyOf(item.RelativePath);
            if (item.State == CompareState.Equal && item.Left is { } l && item.Right is { } r)
                next.Items[key] = Of(item.IsDirectory, l, r);
            else if (done.TryGetValue(key, out var action) && (action == SyncAction.CopyToRight ? item.Left : item.Right) is { } source)
                next.Items[key] = Of(item.IsDirectory, source, source); // la copie garde la taille et la date
            else if (prev?.TryGetValue(key, out var before) == true)
                next.Items[key] = before;
        }
        next.Reported = plan.Issues.Select(i => i.Key).ToList();
        return next;
    }

    /// <summary>Problèmes pas encore signalés lors d'un passage précédent.</summary>
    public static IReadOnlyList<AutoSyncIssue> NewIssues(AutoSyncPlan plan, SyncSnapshot? previous)
    {
        var known = new HashSet<string>(previous?.Reported ?? [], Keys);
        return plan.Issues.Where(i => !known.Contains(i.Key)).ToList();
    }

    private static SyncSnapshotItem Of(bool dir, FileEntry l, FileEntry r) =>
        new(dir, dir ? 0 : l.Size, dir ? default : Utc(l.LastWriteTime), dir ? 0 : r.Size, dir ? default : Utc(r.LastWriteTime));

    private static DateTime Utc(DateTime t) => t.Kind == DateTimeKind.Utc ? t : t.ToUniversalTime();

    /// <summary>Changé depuis la dernière fois : autre taille, ou date décalée de plus de 2 secondes (clés en FAT).</summary>
    private static bool Changed(FileEntry now, long size, DateTime timeUtc) =>
        now.Size != size || (Utc(now.LastWriteTime) - timeUtc).Duration() > TimeSpan.FromSeconds(2);

    private static SyncAction Allowed(SyncAction action, SyncDirection direction) => direction switch
    {
        SyncDirection.ToRight => action == SyncAction.CopyToRight ? action : SyncAction.None,
        SyncDirection.ToLeft => action == SyncAction.CopyToLeft ? action : SyncAction.None,
        _ => action,
    };
}

/// <summary>Mémoires des synchronisations automatiques (dossier « sync-state » à côté des réglages), une par paire de dossiers.</summary>
public sealed class AutoSyncStateStore(string directory)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = false, Converters = { new JsonStringEnumConverter() } };

    /// <summary>
    /// Une mémoire ne vaut que pour ces dossiers et ce filtre : changer l'un d'eux repart de zéro (premier passage).
    /// Le nom du profil n'en fait pas partie : le renommer garde la mémoire.
    /// </summary>
    public string FileOf(SyncProfile p)
    {
        var id = $"{p.Left}\n{p.Right}\n{p.NameMask}\n{p.Recursive}";
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id)))[..20].ToLowerInvariant();
        return Path.Combine(directory, hash + ".json");
    }

    /// <summary>Mémoire du profil ; null si aucune (ou illisible) : le prochain passage est un premier passage.</summary>
    public SyncSnapshot? Load(SyncProfile p)
    {
        try
        {
            var file = FileOf(p);
            return File.Exists(file) ? JsonSerializer.Deserialize<SyncSnapshot>(File.ReadAllText(file), Options) : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException) { return null; }
    }

    /// <summary>Écriture atomique.</summary>
    public void Save(SyncProfile p, SyncSnapshot snapshot)
    {
        Directory.CreateDirectory(directory);
        var file = FileOf(p);
        var temp = file + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(snapshot, Options));
        File.Move(temp, file, overwrite: true);
    }

    public void Delete(SyncProfile p)
    {
        try { File.Delete(FileOf(p)); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}

/// <summary>Ce qu'a fait un passage de synchronisation automatique.</summary>
/// <param name="NewIssues">Problèmes nouveaux depuis le passage précédent (à signaler).</param>
public sealed record AutoSyncResult(IReadOnlyList<(CompareItem Item, SyncAction Action)> Copied, IReadOnlyList<AutoSyncIssue> Issues, IReadOnlyList<AutoSyncIssue> NewIssues);

/// <summary>Un passage complet : comparer, décider, copier, retenir.</summary>
public static class AutoSyncRunner
{
    public static CompareOptions OptionsOf(SyncProfile p) => new()
    {
        Recursive = p.Recursive,
        CompareContent = p.CompareContent,
        IgnoreDate = p.IgnoreDate,
        Bidirectional = p.Direction == SyncDirection.Both,
        NameMask = string.IsNullOrWhiteSpace(p.NameMask) ? "*" : p.NameMask,
    };

    /// <summary>
    /// La mémoire n'est mise à jour qu'après une copie réussie : en cas d'erreur, le passage suivant reprend
    /// (ce qui a déjà été copié est alors vu « identique »).
    /// </summary>
    public static async Task<AutoSyncResult> RunAsync(SyncProfile profile, SyncSide left, SyncSide right, AutoSyncStateStore states,
        IProgress<TransferProgress>? progress = null, CancellationToken ct = default)
    {
        var previous = states.Load(profile);
        var items = await FolderComparer.CompareAsync(left, right, OptionsOf(profile), null, ct).ConfigureAwait(false);
        var plan = AutoSyncPlanner.Plan(items, profile.Direction, previous);
        if (plan.Actions.Count > 0)
            await FolderSync.ExecuteAsync(left, right, plan.Actions, progress, ct).ConfigureAwait(false);
        states.Save(profile, AutoSyncPlanner.NextSnapshot(items, plan, previous));
        return new AutoSyncResult(plan.Actions, plan.Issues, AutoSyncPlanner.NewIssues(plan, previous));
    }
}
