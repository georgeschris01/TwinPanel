// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
namespace TwinPanel.Core.About;

/// <summary>
/// Nouveautés de la version installée (fenêtre « À propos » → « Nouveautés de cette version »).
/// À réécrire à chaque nouvelle version : seulement ce qui a changé depuis la précédente.
/// Version actuelle : Windows 0.8.16, Linux 0.1.20.
/// </summary>
public static class ReleaseNotes
{
    /// <summary>Corrections de bug. windows : faux sous Linux (les lignes propres à Windows sont retirées).</summary>
    public static IReadOnlyList<string> Fixes(bool windows) => [];

    /// <summary>Nouvelles fonctionnalités. windows : faux sous Linux (les lignes propres à Windows sont retirées).</summary>
    public static IReadOnlyList<string> Features(bool windows) =>
    [
        L.T("Autres langues : TwinPanel peut être traduit par ses utilisateurs (Options → Affichage → Traduire TwinPanel). Un classeur Excel à remplir, essayé tout de suite dans TwinPanel, puis envoyé par une Issue ; une langue incomplète s'affiche avec sa part traduite, le reste en anglais."),
        L.T("Journal de fonctionnement (≡ → Aide) : démarrage, connexions, mises à jour, erreurs, avec des cases pour choisir ce qu'on voit, un mode dépannage et « Signaler un bug… ». Aucun chemin, nom de serveur ni mot de passe n'y est écrit."),
        L.T("Synchronisation automatique : un profil coché « Synchroniser automatiquement » se synchronise tout seul tant que TwinPanel est ouvert, sans rien supprimer ; un fichier modifié des deux côtés est laissé tel quel et signalé (indicateur « Synchro auto » en haut)."),
        L.T("Journal des opérations (Ctrl+J) : chaque copie, déplacement, renommage, suppression ou création, sur le PC et sur les serveurs, gardé 90 jours, avec recherche et « Aller à l'emplacement »."),
        L.T("Ctrl+Z annule la dernière opération qui peut l'être (déplacement, renommage, création), et le journal annule n'importe laquelle, après confirmation et sans rien écraser."),
        L.T("Suppression sur un serveur : la confirmation dit combien de fichiers et de dossiers seront effacés, et Entrée ne supprime plus (« Annuler » choisi d'avance)."),
    ];
}
