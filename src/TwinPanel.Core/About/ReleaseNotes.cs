// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
namespace TwinPanel.Core.About;

/// <summary>
/// Nouveautés de la version installée (fenêtre « À propos » → « Nouveautés de cette version »).
/// À réécrire à chaque nouvelle version : seulement ce qui a changé depuis la précédente.
/// Version actuelle : Windows 0.8.17, Linux 0.1.21.
/// </summary>
public static class ReleaseNotes
{
    /// <summary>Corrections de bug. windows : faux sous Linux (les lignes propres à Windows sont retirées).</summary>
    public static IReadOnlyList<string> Fixes(bool windows) => [];

    /// <summary>Nouvelles fonctionnalités. windows : faux sous Linux (les lignes propres à Windows sont retirées).</summary>
    public static IReadOnlyList<string> Features(bool windows) =>
    [
        L.T("Choix d'un dossier (bouton « … » des cases de chemin) : une seule fenêtre pour le PC et les serveurs, avec à gauche les favoris, les dossiers habituels, les disques et les connexions enregistrées, pour passer de l'un à l'autre sans rien taper."),
        L.T("Autres langues : TwinPanel peut être traduit par ses utilisateurs (Options → Affichage → Traduire TwinPanel). Un classeur Excel à remplir, essayé tout de suite dans TwinPanel, puis envoyé par une Issue ; une langue incomplète s'affiche avec sa part traduite, le reste en anglais."),
        L.T("Journal de fonctionnement (≡ → Aide) : démarrage, connexions, mises à jour, erreurs, avec des cases pour choisir ce qu'on voit, un mode dépannage et « Signaler un bug… ». Aucun chemin, nom de serveur ni mot de passe n'y est écrit."),
    ];
}
