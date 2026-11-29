// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
namespace TwinPanel.Core.Terminal;

/// <summary>Onglets des terminaux : nom affiché, et place des onglets épinglés (toujours au début de leur côté).</summary>
public static class TerminalTabRules
{
    /// <summary>Le nom donné par l'utilisateur passe avant tout ; sinon le nom automatique, avec le rang des copies.</summary>
    public static string Title(string customName, string automaticName, int copyNumber) =>
        customName.Length > 0 ? customName : copyNumber > 1 ? $"{automaticName} ({copyNumber})" : automaticName;

    /// <summary>Nom à retenir après la saisie : vide, ou égal au nom automatique, rend le nom automatique.</summary>
    public static string CustomName(string typed, string automaticTitle)
    {
        var name = typed.Trim();
        return name == automaticTitle ? string.Empty : name;
    }

    /// <summary>Place d'un onglet qui arrive parmi les autres : un épinglé après les épinglés, un autre à la fin.</summary>
    public static int InsertIndex(IReadOnlyList<bool> othersPinned, bool pinned) =>
        pinned ? PinnedCount(othersPinned) : othersPinned.Count;

    /// <summary>Place d'un onglet qu'on vient d'épingler (dernier des épinglés) ou de détacher (premier des autres).</summary>
    public static int IndexAfterPinChange(IReadOnlyList<bool> othersPinned) => PinnedCount(othersPinned);

    /// <summary>Premier de ces dossiers qui existe encore (dernier dossier, dossier de départ, dossier personnel) ; sinon le dernier de la liste.</summary>
    public static string StartFolder(Func<string, bool> exists, params string?[] folders) =>
        folders.FirstOrDefault(f => !string.IsNullOrEmpty(f) && exists(f)) ?? folders[^1] ?? string.Empty;

    private static int PinnedCount(IReadOnlyList<bool> pinned) => pinned.TakeWhile(p => p).Count();
}
