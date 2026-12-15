// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
namespace TwinPanel.Core.About;

/// <summary>
/// Nouveautés de la version installée (fenêtre « À propos » → « Nouveautés de cette version »).
/// À réécrire à chaque nouvelle version : seulement ce qui a changé depuis la précédente.
/// Version actuelle : Windows 0.8.15, Linux 0.1.18.
/// </summary>
public static class ReleaseNotes
{
    /// <summary>Corrections de bug. windows : faux sous Linux (les lignes propres à Windows sont retirées).</summary>
    public static IReadOnlyList<string> Fixes(bool windows) => [];

    /// <summary>Nouvelles fonctionnalités. windows : faux sous Linux (les lignes propres à Windows sont retirées).</summary>
    public static IReadOnlyList<string> Features(bool windows) =>
    [
        L.T("Synchronisation automatique : un profil coché « Synchroniser automatiquement » se synchronise tout seul tant que TwinPanel est ouvert, sans rien supprimer ; un fichier modifié des deux côtés est laissé tel quel et signalé (indicateur « Synchro auto » en haut)."),
        L.T("Journal des opérations (Ctrl+J) : chaque copie, déplacement, renommage, suppression ou création, sur le PC et sur les serveurs, gardé 90 jours, avec recherche et « Aller à l'emplacement »."),
        L.T("Ctrl+Z annule la dernière opération qui peut l'être (déplacement, renommage, création), et le journal annule n'importe laquelle, après confirmation et sans rien écraser."),
        L.T("Suppression sur un serveur : la confirmation dit combien de fichiers et de dossiers seront effacés, et Entrée ne supprime plus (« Annuler » choisi d'avance)."),
        L.T("Capacité du disque en bas de chaque panneau, à côté du total des fichiers : jauge et « 120 Go libres sur 476 Go ». Aussi sur les serveurs SFTP, SCP et WebDAV qui la donnent."),
        L.T("Une petite jauge sous chaque disque de la barre des lecteurs (rouge au-delà de 90 % utilisés)."),
        L.T("Vue « Ce PC » (Alt+F1, ou le bouton en forme d'écran au début de la barre des lecteurs) : tous les disques avec leur nom, une grande jauge et leur place libre ; un clic ouvre le disque."),
        L.T("Cases de chemin (F5 / F6, Recherche, Synchronisation, Ctrl+L) : Tab complète le nom du dossier, Maj+Tab revient ; bouton « … » pour choisir un dossier."),
        L.T("Sur un serveur, le bouton « … » ouvre une fenêtre qui parcourt ses dossiers (avec « Nouveau dossier… ») ; une connexion fermée est rouverte."),
    ];
}
