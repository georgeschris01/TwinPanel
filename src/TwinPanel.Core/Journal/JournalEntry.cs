// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using System.Text.Json.Serialization;

namespace TwinPanel.Core.Journal;

/// <summary>Sorte d'opération notée dans le journal (valeur enregistrée : ne jamais renommer).</summary>
public enum JournalKind
{
    Copy,
    Move,
    Rename,
    MultiRename,
    Delete,
    Trash,
    CreateFolder,
    CreateFile,
    Restore,
    Extract,
    Pack,
    Undo,
    Sync,
}

/// <summary>Issue d'une opération (valeur enregistrée : ne jamais renommer).</summary>
public enum JournalResult { Running, Done, Failed, Cancelled }

/// <summary>Un élément déplacé ou renommé : d'où il vient, où il est arrivé (chemins tels qu'affichés dans un panneau).</summary>
public sealed record JournalMove(string From, string To);

/// <summary>
/// Une ligne du journal des opérations. Les chemins sont ceux des panneaux : « D:\Photos\a.jpg » sur le PC,
/// « sftp://nom/dossier/a.jpg » sur un serveur (nom de la connexion, jamais d'identifiant ni de mot de passe).
/// </summary>
public sealed class JournalEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>Début de l'opération.</summary>
    public DateTimeOffset Time { get; set; }
    public DateTimeOffset? Finished { get; set; }
    public JournalKind Kind { get; set; }
    /// <summary>Connexion d'où partent les éléments (nom de sa fiche) ; null : le PC.</summary>
    public string? SourceServer { get; set; }
    /// <summary>Connexion où ils arrivent ; null : le PC (ou pas de destination).</summary>
    public string? TargetServer { get; set; }
    /// <summary>Fiche de connexion à rouvrir pour annuler sur un serveur.</summary>
    public Guid? ProfileId { get; set; }
    /// <summary>Éléments touchés (chemins complets).</summary>
    public List<string> Items { get; set; } = [];
    /// <summary>Dossier d'arrivée (copie, déplacement, extraction) ou archive créée.</summary>
    public string? Destination { get; set; }
    /// <summary>Ce qui peut être remis en place : seulement les éléments qui n'écrasaient rien à l'arrivée.</summary>
    public List<JournalMove> Moves { get; set; } = [];
    public JournalResult Result { get; set; }
    public string? Error { get; set; }
    /// <summary>Opération annulée (bouton « Annuler » ou Ctrl+Z) : quand.</summary>
    public DateTimeOffset? UndoneAt { get; set; }
    /// <summary>Pour une ligne « Annulation » : l'opération annulée.</summary>
    public Guid? UndoOf { get; set; }
    /// <summary>Synchronisation automatique : le nom de son profil (null pour une synchronisation lancée à la main).</summary>
    public string? AutoSyncProfile { get; set; }

    /// <summary>Lue dans le fichier avec « en cours » alors qu'aucune opération de cette fenêtre ne la fait : TwinPanel a été fermé ou s'est arrêté.</summary>
    [JsonIgnore] public bool Interrupted { get; set; }

    /// <summary>Peut être annulée : déplacement, renommage ou création, pas encore annulé, et opération terminée (même en partie).</summary>
    [JsonIgnore]
    public bool CanUndo => UndoneAt is null && (Result != JournalResult.Running || Interrupted) && Kind switch
    {
        JournalKind.Move or JournalKind.Rename or JournalKind.MultiRename => Moves.Count > 0,
        JournalKind.CreateFolder or JournalKind.CreateFile => Result == JournalResult.Done && Items.Count == 1,
        _ => false,
    };

    /// <summary>Copie indépendante (enregistrée telle quelle, même si l'original change pendant l'écriture).</summary>
    public JournalEntry Clone()
    {
        var copy = (JournalEntry)MemberwiseClone();
        copy.Items = [.. Items];
        copy.Moves = [.. Moves];
        return copy;
    }
}
