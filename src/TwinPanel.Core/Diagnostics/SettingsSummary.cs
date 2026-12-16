// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using System.Collections;
using System.Globalization;
using System.Reflection;
using TwinPanel.Core.Settings;

namespace TwinPanel.Core.Diagnostics;

/// <summary>
/// Rapport de bug : les réglages qui diffèrent de ceux d'origine. Seulement des cases, des choix et des nombres
/// (jamais un texte libre, un chemin, un programme choisi ni une liste : pour une liste, seulement son nombre d'éléments).
/// </summary>
public static class SettingsSummary
{
    // Parties des réglages parcourues (les autres contiennent des dossiers, des onglets ou des tailles de fenêtres).
    private static readonly string[] Sections = [nameof(AppSettings.Appearance), nameof(AppSettings.Behavior), nameof(AppSettings.Startup), nameof(AppSettings.Terminal)];

    // Textes qui ne sont que des choix (jamais un nom ni un chemin).
    private static readonly HashSet<string> ChoiceTexts = [nameof(AppSettings.Theme), nameof(AppSettings.Language)];

    // Listes dont seul le nombre d'éléments est donné.
    private static readonly string[] Counted = [nameof(AppSettings.Shortcuts), nameof(AppSettings.ButtonBar), nameof(AppSettings.StartMenu), nameof(AppSettings.EditorRules), nameof(AppSettings.Favorites)];

    public static IReadOnlyList<string> Describe(AppSettings settings)
    {
        var defaults = new AppSettings();
        var lines = new List<string>();
        Compare(string.Empty, settings, defaults, lines, root: true);
        foreach (var name in Sections)
        {
            var p = typeof(AppSettings).GetProperty(name)!;
            if (p.GetValue(settings) is { } value && p.GetValue(defaults) is { } original) Compare(name + ".", value, original, lines, root: false);
        }
        foreach (var name in Counted)
            if (typeof(AppSettings).GetProperty(name)!.GetValue(settings) is ICollection { Count: > 0 } list)
                lines.Add(L.F("{0} : {1} élément(s)", name, list.Count));
        return lines;
    }

    private static void Compare(string prefix, object value, object original, List<string> lines, bool root)
    {
        foreach (var p in value.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!p.CanRead || !p.CanWrite || p.GetIndexParameters().Length > 0) continue;
            var t = Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType;
            bool simple = t == typeof(bool) || t.IsEnum || t == typeof(int) || t == typeof(double) || t == typeof(long);
            if (!simple && !(t == typeof(string) && ChoiceTexts.Contains(p.Name))) continue;
            // Taille et place de la fenêtre : propres à l'écran, sans intérêt pour un bug.
            if (root && p.Name.StartsWith("Window", StringComparison.Ordinal)) continue;
            var now = p.GetValue(value);
            var before = p.GetValue(original);
            if (Equals(now, before)) continue;
            lines.Add($"{prefix}{p.Name} = {Text(now)}");
        }
    }

    private static string Text(object? v) => v switch
    {
        null => "—",
        string { Length: 0 } => "—",
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => v.ToString() ?? "—",
    };
}
