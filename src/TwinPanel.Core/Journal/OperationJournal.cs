// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TwinPanel.Core.Journal;

/// <summary>
/// Journal des opérations sur les fichiers (operations-journal.jsonl, dans le dossier des réglages).
/// Une ligne JSON est ajoutée au début et à la fin de chaque opération : rien ne se perd si TwinPanel s'arrête,
/// et plusieurs fenêtres peuvent écrire en même temps. À la lecture, la dernière ligne d'une opération l'emporte.
/// Les opérations de plus de 90 jours sont effacées. Une écriture impossible (disque plein…) ne gêne jamais l'opération.
/// </summary>
public sealed class OperationJournal
{
    public const string FileName = "operations-journal.jsonl";
    public static readonly TimeSpan KeepFor = TimeSpan.FromDays(90);

    private static readonly JsonSerializerOptions Options = new() { Converters = { new JsonStringEnumConverter() } };

    private readonly string _file;
    private readonly Func<DateTimeOffset> _now;
    private readonly object _lock = new();
    /// <summary>Opérations commencées par cette fenêtre et pas encore terminées.</summary>
    private readonly HashSet<Guid> _running = [];

    public OperationJournal(string file, Func<DateTimeOffset>? now = null)
    {
        _file = file;
        _now = now ?? (() => DateTimeOffset.Now);
    }

    public string FilePath => _file;

    /// <summary>Une ligne a été ajoutée ou modifiée (appelé depuis n'importe quel fil).</summary>
    public event EventHandler? Changed;

    /// <summary>Une opération commence (elle apparaît « en cours »).</summary>
    public void Begin(JournalEntry entry)
    {
        lock (_lock)
        {
            if (entry.Time == default) entry.Time = _now();
            entry.Result = JournalResult.Running;
            entry.Finished = null;
            entry.Error = null;
            _running.Add(entry.Id);
        }
        Write(entry);
    }

    /// <summary>Une opération se termine.</summary>
    public void Finish(JournalEntry entry, JournalResult result, string? error = null)
    {
        lock (_lock)
        {
            entry.Result = result;
            entry.Error = string.IsNullOrWhiteSpace(error) ? null : error;
            entry.Finished = _now();
            _running.Remove(entry.Id);
        }
        Write(entry);
    }

    /// <summary>Opération immédiate (renommage, nouveau dossier…) : notée déjà terminée.</summary>
    public void Record(JournalEntry entry, JournalResult result = JournalResult.Done, string? error = null)
    {
        lock (_lock)
        {
            if (entry.Time == default) entry.Time = _now();
        }
        Finish(entry, result, error);
    }

    /// <summary>L'opération a été annulée par l'utilisateur ; une ligne « Annulation » la suit.</summary>
    public JournalEntry MarkUndone(JournalEntry original, IReadOnlyList<string> restored, string? problems)
    {
        lock (_lock) original.UndoneAt = _now();
        Write(original);
        var undo = new JournalEntry
        {
            Kind = JournalKind.Undo,
            UndoOf = original.Id,
            SourceServer = original.TargetServer ?? original.SourceServer,
            ProfileId = original.ProfileId,
            Items = [.. restored],
        };
        Record(undo, restored.Count > 0 ? JournalResult.Done : JournalResult.Failed, problems);
        return undo;
    }

    /// <summary>
    /// Toutes les opérations des 90 derniers jours, la plus récente en premier (relu dans le fichier : celles des autres fenêtres
    /// y sont aussi). Les lignes abîmées sont ignorées ; le fichier est raccourci quand il contient des lignes inutiles.
    /// </summary>
    public IReadOnlyList<JournalEntry> Load()
    {
        lock (_lock)
        {
            var (entries, lines) = ReadAll();
            var limit = _now() - KeepFor;
            var kept = entries.Values.Where(e => e.Time >= limit).ToList();
            foreach (var e in kept)
                e.Interrupted = e.Result == JournalResult.Running && !_running.Contains(e.Id);
            // Opérations trop anciennes, ou beaucoup de lignes en double (début + fin) : on réécrit le fichier (une ligne par opération).
            if (kept.Count != entries.Count || lines > kept.Count * 3 / 2 + 100) Rewrite(kept);
            return kept.OrderByDescending(e => e.Time).ThenByDescending(e => e.Finished).ToList();
        }
    }

    /// <summary>La dernière opération qu'on peut encore annuler (Ctrl+Z), ou null.</summary>
    public JournalEntry? LastUndoable() => Load().FirstOrDefault(e => e.CanUndo);

    // ---------------------------------------------------------------------

    private (Dictionary<Guid, JournalEntry> Entries, int Lines) ReadAll()
    {
        var entries = new Dictionary<Guid, JournalEntry>();
        int lines = 0;
        try
        {
            if (!File.Exists(_file)) return (entries, 0);
            using var stream = new FileStream(_file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            string? line;
            while ((line = reader.ReadLine()) is not null)
            {
                if (line.Length == 0) continue;
                lines++;
                try
                {
                    if (JsonSerializer.Deserialize<JournalEntry>(line, Options) is { } e && e.Id != Guid.Empty)
                        entries[e.Id] = e; // la dernière ligne d'une opération l'emporte
                }
                catch (JsonException) { /* ligne abîmée (arrêt pendant l'écriture) : ignorée */ }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return (entries, lines);
    }

    private void Rewrite(List<JournalEntry> kept)
    {
        try
        {
            var temp = _file + ".tmp";
            var text = new StringBuilder();
            foreach (var e in kept.OrderBy(e => e.Time)) text.Append(JsonSerializer.Serialize(e, Options)).Append('\n');
            File.WriteAllText(temp, text.ToString(), new UTF8Encoding(false));
            File.Move(temp, _file, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* on réessaiera à la prochaine lecture */ }
    }

    private void Write(JournalEntry entry)
    {
        lock (_lock)
        {
            try
            {
                var line = JsonSerializer.Serialize(entry.Clone(), Options) + "\n";
                Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
                using var stream = new FileStream(_file, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                var bytes = Encoding.UTF8.GetBytes(line);
                stream.Write(bytes, 0, bytes.Length);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException) { return; }
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
