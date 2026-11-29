// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
namespace TwinPanel.Core.About;

/// <summary>
/// Nouveautés de la version installée (fenêtre « À propos » → « Nouveautés de cette version »).
/// À réécrire à chaque nouvelle version : seulement ce qui a changé depuis la précédente.
/// Version actuelle : Windows 0.8.13, Linux 0.1.17.
/// </summary>
public static class ReleaseNotes
{
    /// <summary>Corrections de bug. windows : faux sous Linux (les lignes propres à Windows sont retirées).</summary>
    public static IReadOnlyList<string> Fixes(bool windows) => [];

    /// <summary>Nouvelles fonctionnalités. windows : faux sous Linux (les lignes propres à Windows sont retirées).</summary>
    public static IReadOnlyList<string> Features(bool windows) =>
    [
        L.T("Mise à jour automatique : TwinPanel propose les nouvelles versions, les télécharge, les vérifie et les installe en un clic. Chaque fichier est signé par l'auteur."),
        L.T("Options → Mises à jour : versions stables ou préversions (versions de test), recherche au démarrage ou seulement à la demande (≡ → Aide → Rechercher une mise à jour)."),
    ];
}
