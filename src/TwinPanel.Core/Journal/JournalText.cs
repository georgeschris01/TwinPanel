// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using System.Globalization;
using System.Text;

namespace TwinPanel.Core.Journal;

/// <summary>Filtre par sorte d'opération dans la fenêtre du journal.</summary>
public enum JournalCategory { All, CopyMove, Rename, Delete, Create, Undo }

/// <summary>Textes et recherche du journal des opérations (affichés dans la langue choisie, jamais enregistrés).</summary>
public static class JournalText
{
    public static string KindLabel(JournalKind kind) => kind switch
    {
        JournalKind.Copy => L.T("Copie"),
        JournalKind.Move => L.T("Déplacement"),
        JournalKind.Rename => L.T("Renommage"),
        JournalKind.MultiRename => L.T("Renommage multiple"),
        JournalKind.Delete => L.T("Suppression définitive"),
        JournalKind.Trash => L.T("Mise à la corbeille"),
        JournalKind.CreateFolder => L.T("Nouveau dossier"),
        JournalKind.CreateFile => L.T("Nouveau fichier"),
        JournalKind.Restore => L.T("Restauration depuis la corbeille"),
        JournalKind.Extract => L.T("Extraction"),
        JournalKind.Pack => L.T("Création d'une archive"),
        JournalKind.Undo => L.T("Annulation"),
        JournalKind.Sync => L.T("Synchronisation"),
        _ => kind.ToString(),
    };

    public static string ResultLabel(JournalEntry e) =>
        e.UndoneAt is not null ? L.T("Annulée")
        : e.Interrupted ? L.T("Non terminée")
        : e.Result switch
        {
            JournalResult.Running => L.T("En cours"),
            JournalResult.Done => L.T("Réussie"),
            JournalResult.Failed => L.T("Échec"),
            JournalResult.Cancelled => L.T("Arrêtée"),
            _ => string.Empty,
        };

    /// <summary>« PC », « emby », « PC → emby »…</summary>
    public static string Place(JournalEntry e)
    {
        var from = e.SourceServer ?? L.T("PC");
        if (e.Destination is null || e.Kind is JournalKind.Rename or JournalKind.MultiRename or JournalKind.Undo) return from;
        var to = e.TargetServer ?? L.T("PC");
        return from == to ? from : $"{from} → {to}";
    }

    /// <summary>Ce qui a été touché, en peu de mots : « « Clara Luciani » » ou « 12 éléments ».</summary>
    public static string What(JournalEntry e) =>
        e.Items.Count switch
        {
            0 => string.Empty,
            1 => $"« {JournalUndo.NameOf(e.Items[0])} »",
            _ => L.F("{0} éléments", e.Items.Count),
        };

    /// <summary>Résumé d'une ligne : « Déplacement de « a » vers sftp://emby/media ».</summary>
    public static string Summary(JournalEntry e, Func<Guid, JournalEntry?>? find = null)
    {
        if (e.Kind == JournalKind.Undo)
            return e.UndoOf is { } id && find?.Invoke(id) is { } original
                ? L.F("Annulation : {0}", Summary(original))
                : L.T("Annulation d'une opération");
        var what = What(e);
        if (e.Kind == JournalKind.Rename && e.Moves.Count == 1)
            return L.F("Renommage de « {0} » en « {1} »", JournalUndo.NameOf(e.Moves[0].From), JournalUndo.NameOf(e.Moves[0].To));
        if (e.Kind is JournalKind.CreateFolder or JournalKind.CreateFile)
            return $"{KindLabel(e.Kind)} {what}";
        if (e.Kind == JournalKind.Sync)
            return e.AutoSyncProfile is { } profile
                ? L.F("Synchronisation automatique « {0} » : {1} fichier(s) copié(s)", profile, e.Items.Count)
                : L.F("Synchronisation : {0} fichier(s) copié(s)", e.Items.Count);
        if (e.Destination is { } dest && e.Kind is not (JournalKind.Delete or JournalKind.Trash))
            return e.Kind == JournalKind.Pack ? L.F("{0} {1} depuis {2}", KindLabel(e.Kind), $"« {JournalUndo.NameOf(dest)} »", what)
                                             : L.F("{0} de {1} vers {2}", KindLabel(e.Kind), what, dest);
        return L.F("{0} de {1}", KindLabel(e.Kind), what);
    }

    /// <summary>Tout le détail d'une opération, pour le bas de la fenêtre et « Copier les détails ».</summary>
    public static string Details(JournalEntry e, Func<Guid, JournalEntry?>? find = null)
    {
        var text = new StringBuilder();
        text.AppendLine(Summary(e, find));
        text.AppendLine(L.F("Date : {0}", e.Time.LocalDateTime.ToString("G", CultureInfo.CurrentCulture)));
        if (e.Finished is { } end) text.AppendLine(L.F("Fin : {0}", end.LocalDateTime.ToString("G", CultureInfo.CurrentCulture)));
        text.AppendLine(L.F("Emplacement : {0}", Place(e)));
        text.AppendLine(L.F("Résultat : {0}", ResultLabel(e)));
        if (e.Error is { } error) text.AppendLine(L.F("Message : {0}", error));
        if (e.UndoneAt is { } undone) text.AppendLine(L.F("Annulée le {0}", undone.LocalDateTime.ToString("G", CultureInfo.CurrentCulture)));
        if (e.Destination is { } dest) text.AppendLine(L.F("Destination : {0}", dest));
        text.AppendLine();
        if (e.Kind is JournalKind.Rename or JournalKind.MultiRename && e.Moves.Count > 0)
            foreach (var m in e.Moves) text.AppendLine($"{m.From}  →  {JournalUndo.NameOf(m.To)}");
        else
            foreach (var item in e.Items) text.AppendLine(item);
        text.AppendLine();
        text.Append(UndoHint(e));
        return text.ToString().TrimEnd();
    }

    /// <summary>Pourquoi on peut (ou pas) annuler cette opération.</summary>
    public static string UndoHint(JournalEntry e)
    {
        if (e.UndoneAt is not null) return L.T("Déjà annulée.");
        if (e.CanUndo) return L.T("Peut être annulée (bouton « Annuler cette opération » ou Ctrl+Z pour la dernière).");
        if (e.Result == JournalResult.Running && !e.Interrupted) return L.T("En cours : elle pourra être annulée une fois terminée.");
        return e.Kind switch
        {
            JournalKind.Trash => L.T("Annulation : ouvre la corbeille et restaure les éléments."),
            JournalKind.Delete => L.T("Suppression définitive : elle ne peut pas être annulée."),
            JournalKind.Copy => L.T("Une copie ne s'annule pas : supprime les copies toi-même si besoin."),
            JournalKind.Move when e.SourceServer != e.TargetServer => L.T("Déplacement entre le PC et un serveur, ou entre deux serveurs : à refaire dans l'autre sens toi-même."),
            JournalKind.Move or JournalKind.Rename or JournalKind.MultiRename => L.T("Rien à remettre en place (les éléments en écrasaient d'autres, ou rien n'a été fait)."),
            _ => L.T("Cette opération ne peut pas être annulée."),
        };
    }

    /// <summary>
    /// Où aller pour voir le résultat : dossier d'arrivée (copie, déplacement), sinon dossier de l'élément ;
    /// Name : l'élément à montrer sous le curseur.
    /// </summary>
    public static (string Folder, string? Name) Location(JournalEntry e)
    {
        var first = e.Moves.Count > 0 ? e.Moves[0].To : e.Items.FirstOrDefault();
        if (e.Kind is JournalKind.Copy or JournalKind.Move or JournalKind.Extract && e.Destination is { } dest)
            return (dest, first is null ? null : JournalUndo.NameOf(first));
        if (e.Kind == JournalKind.Pack && e.Destination is { } archive)
            return (JournalUndo.ParentOf(archive), JournalUndo.NameOf(archive));
        if (first is null) return (e.Destination ?? string.Empty, null);
        return (JournalUndo.ParentOf(first), JournalUndo.NameOf(first));
    }

    public static bool InCategory(JournalEntry e, JournalCategory category) => category switch
    {
        JournalCategory.All => true,
        JournalCategory.CopyMove => e.Kind is JournalKind.Copy or JournalKind.Move or JournalKind.Restore or JournalKind.Extract or JournalKind.Pack or JournalKind.Sync,
        JournalCategory.Rename => e.Kind is JournalKind.Rename or JournalKind.MultiRename,
        JournalCategory.Delete => e.Kind is JournalKind.Delete or JournalKind.Trash,
        JournalCategory.Create => e.Kind is JournalKind.CreateFolder or JournalKind.CreateFile,
        JournalCategory.Undo => e.Kind == JournalKind.Undo,
        _ => true,
    };

    /// <summary>
    /// Recherche : chaque mot tapé doit se trouver dans un chemin, la destination, un nom de connexion ou le message d'erreur
    /// (sans tenir compte des majuscules ni des accents).
    /// </summary>
    public static bool Matches(JournalEntry e, string? search, JournalCategory category, DateTimeOffset? since)
    {
        if (since is { } from && e.Time < from) return false;
        if (!InCategory(e, category)) return false;
        if (string.IsNullOrWhiteSpace(search)) return true;
        var haystack = Fold(string.Join('\n', e.Items.Concat(e.Moves.Select(m => m.To))
            .Append(e.Destination ?? string.Empty).Append(e.SourceServer ?? string.Empty)
            .Append(e.TargetServer ?? string.Empty).Append(e.Error ?? string.Empty)));
        return search.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(word => haystack.Contains(Fold(word), StringComparison.Ordinal));
    }

    private static string Fold(string text)
    {
        var decomposed = text.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var plain = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) plain.Append(c);
        return plain.ToString();
    }
}
