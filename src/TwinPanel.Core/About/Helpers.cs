// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using TwinPanel.Core.Localization;

namespace TwinPanel.Core.About;

/// <summary>Ce qu'un aidant a apporté (valeur interne : ne jamais renommer).</summary>
public enum HelpKind { Translation, Other }

/// <param name="Name">Nom ou pseudo choisi par l'aidant (sinon son nom GitHub), jamais d'adresse e-mail.</param>
/// <param name="Language">Code de la langue traduite (« nl ») ; pour une autre aide : null.</param>
/// <param name="What">Pour une autre aide : ce qu'elle a apporté, en français (traduit par L.T).</param>
public sealed record Helper(string Name, HelpKind Kind, string? Language = null, string? What = null);

/// <summary>
/// Aidants (demande de Christophe du 16/12/2026) : chaque personne dont la traduction est ajoutée à TwinPanel
/// y figure d'office, dans « À propos » et dans le README (partie « Aidants »).
/// À l'ajout d'une traduction : une ligne ici, le fichier de la langue, et le README français et anglais.
/// </summary>
public static class Helpers
{
    public static IReadOnlyList<Helper> All { get; } =
    [
        // Exemple : new("pseudo", HelpKind.Translation, "nl"),
    ];

    /// <summary>« pseudo (traduction : Nederlands) ».</summary>
    public static string Describe(Helper h) => h.Kind switch
    {
        HelpKind.Translation when h.Language is { } code => L.F("{0} (traduction : {1})", h.Name, L.NativeName(code)),
        _ when h.What is { Length: > 0 } what => $"{h.Name} ({L.T(what)})",
        _ => h.Name,
    };

    /// <summary>Texte de la fenêtre « À propos ».</summary>
    public static string AboutText(IReadOnlyList<Helper> helpers) => helpers.Count == 0
        ? L.T("Aidants : aucun pour l'instant. Envie d'aider à traduire TwinPanel ? Options → Affichage → Traduire TwinPanel.")
        : L.F("Aidants : merci à {0}.", string.Join(", ", helpers.Select(Describe)));

    public static string AboutText() => AboutText(All);
}
