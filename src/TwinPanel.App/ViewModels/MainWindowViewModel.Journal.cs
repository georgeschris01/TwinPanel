// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using TwinPanel.Core.Journal;
using TwinPanel.Core.Remote;

namespace TwinPanel.App.ViewModels;

/// <summary>Journal des opérations : ce qui est noté, la fenêtre (Ctrl+J) et l'annulation (Ctrl+Z).</summary>
public partial class MainWindowViewModel
{
    private OperationJournal? _journal;

    /// <summary>Journal des opérations (operations-journal.jsonl, à côté des réglages).</summary>
    public OperationJournal Journal => _journal ??= CreateJournal();

    private OperationJournal CreateJournal()
    {
        var journal = new OperationJournal(Path.Combine(Path.GetDirectoryName(_store.FilePath)!, OperationJournal.FileName));
        Operations.Journal = journal;
        // Au démarrage : les opérations de plus de 90 jours sont effacées (hors de la fenêtre : elle ne se fige pas).
        _ = Task.Run(journal.Load);
        return journal;
    }

    /// <summary>Nom de la connexion d'un chemin de panneau (null : le PC).</summary>
    private string? ServerNameOf(string? path) =>
        PanelRemotePath.TryParse(path, out var p) ? _remote?.Find(p.Session)?.Profile.Name ?? p.Session : null;

    /// <summary>Une ligne du journal pour des éléments (chemins de panneau) et une éventuelle destination.</summary>
    private JournalEntry NewJournalEntry(JournalKind kind, IEnumerable<string> items, string? destination = null)
    {
        var list = items.ToList();
        var first = list.FirstOrDefault();
        return new JournalEntry
        {
            Kind = kind,
            Items = list,
            Destination = destination,
            SourceServer = ServerNameOf(first),
            TargetServer = destination is null ? null : ServerNameOf(destination),
            ProfileId = _remote?.FindForPath(first ?? string.Empty)?.Profile.Id ?? (destination is null ? null : _remote?.FindForPath(destination)?.Profile.Id),
        };
    }

    /// <summary>Opération immédiate (renommage, nouveau dossier…) : notée tout de suite.</summary>
    private void RecordInJournal(JournalKind kind, IEnumerable<string> items, IEnumerable<JournalMove>? moves = null, string? error = null)
    {
        var entry = NewJournalEntry(kind, items);
        if (error is null && moves is not null) entry.Moves = moves.ToList();
        Journal.Record(entry, error is null ? JournalResult.Done : JournalResult.Failed, error);
    }

    /// <summary>
    /// Déplacement sur le PC : seuls les éléments qui n'écrasaient rien à l'arrivée pourront être remis en place
    /// (un élément qui en remplace un autre, ou qui fusionne avec un dossier existant, ne se « dé-déplace » pas sans risque).
    /// </summary>
    private static List<JournalMove> LocalMoves(IEnumerable<string> sources, string destDir) =>
        sources.Select(s => s.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
               .Select(s => new JournalMove(s, Path.Combine(destDir, Path.GetFileName(s))))
               .Where(m => !File.Exists(m.To) && !Directory.Exists(m.To))
               .ToList();

    // ---- Fenêtre et annulation -----------------------------------------------------------------------------------

    /// <summary>Ctrl+J : la fenêtre du journal des opérations.</summary>
    [RelayCommand]
    private Task ShowJournal() => _dialogs.ShowJournalAsync(Journal, e => UndoJournalEntryAsync(e, confirm: true), GoToJournalEntryAsync);

    /// <summary>≡ → Aide → Journal de fonctionnement… (erreurs, connexions, mises à jour ; mode dépannage ; signaler un bug).</summary>
    [RelayCommand]
    private Task ShowAppLog() => _dialogs.ShowAppLogAsync();

    /// <summary>Ctrl+Z : annule la dernière opération qui peut l'être (déplacement, renommage, création), après confirmation.</summary>
    [RelayCommand]
    private async Task UndoLast()
    {
        var last = await Task.Run(Journal.LastUndoable);
        if (last is null) { StatusMessage = L.T("Rien à annuler."); return; }
        await UndoJournalEntryAsync(last, confirm: true);
    }

    /// <summary>Annule une opération du journal. Vrai si quelque chose a été remis en place.</summary>
    private async Task<bool> UndoJournalEntryAsync(JournalEntry entry, bool confirm)
    {
        if (!entry.CanUndo)
        {
            await _dialogs.ShowErrorAsync(L.T("Annuler une opération"), JournalText.UndoHint(entry));
            return false;
        }
        var when = entry.Time.LocalDateTime.ToString("g", CultureInfo.CurrentCulture);
        if (confirm && !await _dialogs.ConfirmAsync(L.T("Annuler une opération"),
                L.F("Annuler cette opération ?{0}{0}{1}{0}({2}, {3})", Environment.NewLine, JournalText.Summary(entry), when, JournalText.Place(entry))))
            return false;

        if (await JournalPlaceForAsync(entry) is not { } place) return false;
        UndoReport? report = null;
        try
        {
            await _dialogs.RunWithProgressAsync(L.T("Annuler une opération"), L.T("Remise en place…"),
                async (_, ct) => report = await Task.Run(() => JournalUndo.UndoAsync(entry, place, ct), ct));
        }
        catch (IOException ex)
        {
            await _dialogs.ShowErrorAsync(L.T("Annuler une opération"), ex.Message);
            return false;
        }
        if (report is null) return false; // arrêtée par l'utilisateur

        var problems = report.Problems.Count > 0 ? string.Join(Environment.NewLine, report.Problems) : null;
        if (report.Restored.Count > 0) Journal.MarkUndone(entry, report.Restored, problems);
        await RefreshAll();
        if (report.Problems.Count > 0)
            await _dialogs.ShowListAsync(L.T("Annuler une opération"),
                report.Restored.Count > 0 ? L.F("{0} élément(s) remis en place. Ce qui n'a pas pu l'être :", report.Restored.Count)
                                          : L.T("Rien n'a pu être remis en place :"), report.Problems);
        else StatusMessage = L.F("Opération annulée : {0} élément(s) remis en place.", report.Restored.Count);
        return report.Restored.Count > 0;
    }

    /// <summary>Le PC, ou le serveur de l'opération (connexion rouverte avec sa fiche si elle a été fermée).</summary>
    private async Task<IJournalPlace?> JournalPlaceForAsync(JournalEntry entry)
    {
        var sample = entry.Moves.Count > 0 ? entry.Moves[0].To : entry.Items.FirstOrDefault();
        if (!PanelRemotePath.TryParse(sample, out var remote)) return new LocalJournalPlace();

        var session = entry.ProfileId is { } id ? _remote?.FindByProfile(id) : _remote?.Find(remote.Session);
        if (session is null && entry.ProfileId is { } profileId && _connections?.FindProfile(profileId) is { } profile)
            await WithSessionAsync(profile, opened => { session = opened; return Task.CompletedTask; });
        if (session is null)
        {
            await _dialogs.ShowErrorAsync(L.T("Annuler une opération"),
                L.F("Ouvre d'abord la connexion « {0} », puis recommence.", entry.TargetServer ?? entry.SourceServer ?? remote.Session));
            return null;
        }
        return new RemoteJournalPlace(session);
    }

    /// <summary>« Aller à l'emplacement » : le panneau actif ouvre le dossier, curseur sur l'élément.</summary>
    private async Task GoToJournalEntryAsync(JournalEntry entry)
    {
        var (folder, name) = JournalText.Location(entry);
        bool remote = PanelRemotePath.TryParse(folder, out var p);
        if (!remote && !Path.IsPathRooted(folder)) { StatusMessage = L.T("Cette opération n'a pas d'emplacement à ouvrir."); return; }
        if (remote)
        {
            // Le nom court de la connexion a pu changer depuis : on prend celui de la connexion ouverte pour cette fiche.
            var session = entry.ProfileId is { } id ? _remote?.FindByProfile(id) : _remote?.Find(p.Session);
            if (session is null && entry.ProfileId is { } profileId && _connections?.FindProfile(profileId) is { } profile)
                await WithSessionAsync(profile, opened => { session = opened; return Task.CompletedTask; });
            if (session is null)
            {
                StatusMessage = L.F("Ouvre d'abord la connexion « {0} », puis recommence.", entry.TargetServer ?? entry.SourceServer ?? p.Session);
                return;
            }
            folder = (p with { Session = session.Alias }).ToString();
        }
        else if (!Directory.Exists(folder))
        {
            StatusMessage = L.F("Le dossier {0} n'existe plus.", folder);
            return;
        }
        await ActivePanel.Current.NavigateAsync(folder, selectName: name);
    }

    /// <summary>Annulation sur un serveur ouvert : renommages faits par le serveur, jamais rien d'écrasé.</summary>
    private sealed class RemoteJournalPlace(RemoteSession session) : IJournalPlace
    {
        public StringComparer Paths => StringComparer.Ordinal;

        private static string Part(string panelPath) => PanelRemotePath.TryParse(panelPath, out var p) ? p.Path : panelPath;

        public async Task<JournalItemInfo?> StatAsync(string path, CancellationToken ct)
        {
            var item = await session.UseAsync(fs => fs.StatAsync(Part(path), ct), ct).ConfigureAwait(false);
            return item is null ? null : new JournalItemInfo(item.IsDirectory, item.Size);
        }

        public async Task<bool> IsEmptyFolderAsync(string path, CancellationToken ct) =>
            (await session.UseAsync(fs => fs.ListAsync(Part(path), ct), ct).ConfigureAwait(false)).Count == 0;

        public async Task MoveAsync(string from, string to, CancellationToken ct)
        {
            var target = Part(to);
            await session.UseAsync(async fs =>
            {
                if (await fs.StatAsync(target, ct).ConfigureAwait(false) is not null)
                    throw new RemoteException(L.F("« {0} » existe déjà.", target));
                if (RemotePath.Parent(target) is { } parent && await fs.StatAsync(parent, ct).ConfigureAwait(false) is null)
                    await fs.CreateDirectoryAsync(parent, ct).ConfigureAwait(false);
                await fs.RenameAsync(Part(from), target, overwrite: false, ct).ConfigureAwait(false);
            }, ct).ConfigureAwait(false);
        }

        public Task DeleteAsync(string path, bool folder, CancellationToken ct) =>
            session.UseAsync(fs => folder ? fs.DeleteDirectoryAsync(Part(path), ct) : fs.DeleteFileAsync(Part(path), ct), ct);
    }
}
