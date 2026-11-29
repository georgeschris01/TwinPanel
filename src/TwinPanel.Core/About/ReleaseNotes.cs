// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
namespace TwinPanel.Core.About;

/// <summary>
/// Nouveautés de la version installée (fenêtre « À propos » → « Nouveautés de cette version »).
/// À réécrire à chaque nouvelle version : seulement ce qui a changé depuis la précédente.
/// Version actuelle : Windows 0.8.12, Linux 0.1.16.
/// </summary>
public static class ReleaseNotes
{
    /// <summary>Corrections de bug. windows : faux sous Linux (les lignes propres à Windows sont retirées).</summary>
    public static IReadOnlyList<string> Fixes(bool windows) => [];

    /// <summary>Nouvelles fonctionnalités. windows : faux sous Linux (les lignes propres à Windows sont retirées).</summary>
    public static IReadOnlyList<string> Features(bool windows) =>
    [
        L.T("Onglets des terminaux : les renommer (double-clic ou clic droit) et les épingler (clic droit) ; un onglet épinglé reste au début, demande confirmation avant de se fermer et reste ouvert après « exit ». Nom et épingle sont gardés au démarrage suivant."),
        L.T("Panneau « Commandes » du terminal : sa largeur se règle en tirant son bord gauche, elle est gardée."),
        L.T("Terminaux de ce PC : au démarrage suivant, chacun revient dans le dernier dossier où il se trouvait, disque compris (PowerShell, PowerShell 7, cmd, shell de Linux). « Relancer » et « Dupliquer » partent aussi de ce dossier."),
    ];
}
