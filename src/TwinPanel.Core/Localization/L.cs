// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TwinPanel.Core.Localization;

/// <summary>Une langue proposée dans les Options.</summary>
/// <param name="Percent">Part des textes traduits (100 pour le français et l'anglais).</param>
/// <param name="Local">Fichier chargé par un traducteur pour l'essayer (dossier « traductions »), pas livré avec TwinPanel.</param>
public sealed record LanguageInfo(string Code, string NativeName, int Percent, bool Local);

/// <summary>
/// Traduction de l'interface. Le texte français écrit dans le code sert de clé ; un fichier par langue
/// (en.json, nl.json…, intégrés au programme) donne son équivalent. Une langue autre que le français et l'anglais
/// peut être incomplète : un texte qu'elle n'a pas s'affiche en anglais (choix B1 du 16/12/2026), et un texte
/// abîmé (« {0} » perdu) est écarté. La langue est choisie une fois au démarrage (changement après redémarrage).
/// </summary>
public static class L
{
    public const string French = "fr";
    public const string English = "en";
    private const string ResourcePrefix = "TwinPanel.Core.Localization.";
    private const string ResourceSuffix = ".json";

    private static Dictionary<string, string>? _texts;
    private static Dictionary<string, string>? _fallback;
    private static Dictionary<string, string>? _english;

    /// <summary>Langue en service : « fr », « en », « nl »…</summary>
    public static string Language { get; private set; } = French;

    /// <summary>Dossier des traductions chargées pour essai (« traductions » à côté des réglages) ; null : aucun.</summary>
    public static string? LocalDirectory { get; set; }

    /// <summary>Code de langue accepté : « nl », « pt-BR »…</summary>
    public static bool IsValidCode(string? code) =>
        code is not null && Regex.IsMatch(code, "^[a-z]{2,3}(-[A-Z]{2})?$") && TryCulture(code) is not null;

    /// <summary>Langue à utiliser : celle du réglage si elle existe encore, sinon celle du système si TwinPanel l'a, sinon l'anglais.</summary>
    public static string Resolve(string? setting, CultureInfo systemCulture)
    {
        var available = Available().Select(l => l.Code).ToHashSet(StringComparer.Ordinal);
        if (!string.IsNullOrEmpty(setting) && available.Contains(setting)) return setting;
        for (var c = systemCulture; c is not null && c.Name.Length > 0; c = c.Parent)
            if (available.Contains(c.Name)) return c.Name;
        return English;
    }

    /// <summary>Met une langue en service. À appeler avant d'ouvrir la moindre fenêtre.</summary>
    public static void Use(string language)
    {
        if (language == French) { _texts = _fallback = null; Language = French; return; }
        if (language == English) { _texts = LoadEnglish(); _fallback = null; Language = English; return; }
        var texts = Load(language);
        if (texts is null) { Use(English); return; }
        _texts = texts;
        _fallback = LoadEnglish();
        Language = language;
    }

    /// <summary>Texte traduit (sinon en anglais, sinon le français d'origine).</summary>
    public static string T(string french) =>
        _texts is not null && _texts.TryGetValue(french, out var text) ? text
        : _fallback is not null && _fallback.TryGetValue(french, out var english) ? english
        : french;

    /// <summary>Texte traduit dont les {0}, {1}… sont remplacés par les valeurs données.</summary>
    public static string F(string french, params object?[] values) =>
        string.Format(CultureInfo.CurrentCulture, T(french), values);

    /// <summary>Toutes les traductions anglaises (clé : le texte français).</summary>
    public static Dictionary<string, string> LoadEnglish() =>
        _english ??= LoadResource(English) ?? throw new InvalidOperationException("Traductions introuvables dans le programme.");

    /// <summary>Langues proposées : français, anglais, celles livrées avec TwinPanel, puis celles chargées pour essai.</summary>
    public static IReadOnlyList<LanguageInfo> Available()
    {
        var list = new List<LanguageInfo> { new(French, "Français", 100, false), new(English, "English", 100, false) };
        var english = LoadEnglish();
        var codes = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var name in typeof(L).Assembly.GetManifestResourceNames())
            if (name.StartsWith(ResourcePrefix, StringComparison.Ordinal) && name.EndsWith(ResourceSuffix, StringComparison.Ordinal))
                codes.Add(name[ResourcePrefix.Length..^ResourceSuffix.Length]);
        var local = LocalCodes();
        codes.UnionWith(local);
        foreach (var code in codes)
        {
            if (code is French or English || !IsValidCode(code)) continue;
            bool isLocal = local.Contains(code);
            var texts = isLocal ? LoadLocal(code) : LoadResource(code);
            if (texts is null) continue;
            list.Add(new LanguageInfo(code, NativeName(code), Percent(texts, english), isLocal));
        }
        return list;
    }

    /// <summary>Nom de la langue dans cette langue même (« Nederlands », « Deutsch »), pour qu'on retrouve toujours la sienne.</summary>
    public static string NativeName(string code)
    {
        if (code == French) return "Français";
        if (TryCulture(code) is not { } culture) return code;
        var name = culture.NativeName;
        return name.Length == 0 ? code : culture.TextInfo.ToUpper(name[0]) + name[1..];
    }

    /// <summary>Part des textes anglais qui ont leur traduction (de 0 à 100, arrondi vers le bas).</summary>
    public static int Percent(IReadOnlyDictionary<string, string> texts, IReadOnlyDictionary<string, string> english) =>
        english.Count == 0 ? 0 : (int)(100L * english.Keys.Count(texts.ContainsKey) / english.Count);

    /// <summary>
    /// Ne garde que les traductions utilisables : texte connu de TwinPanel, non vide, et mêmes « {0} », « {1} »…
    /// que le français (sinon l'affichage planterait). Les espaces du début et de la fin du français sont remis.
    /// </summary>
    public static Dictionary<string, string> Clean(IEnumerable<KeyValuePair<string, string>> texts, IReadOnlyDictionary<string, string> english)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in texts)
        {
            if (!english.ContainsKey(key) || string.IsNullOrWhiteSpace(value)) continue;
            if (!SamePlaceholders(key, value)) continue;
            var core = value.Trim();
            var lead = key[..(key.Length - key.TrimStart().Length)];
            var trail = key[key.TrimEnd().Length..];
            result[key] = lead + core + trail;
        }
        return result;
    }

    /// <summary>Mêmes numéros entre accolades des deux côtés, et accolades bien formées (string.Format les accepte).</summary>
    public static bool SamePlaceholders(string french, string translated)
    {
        var a = Placeholders(french);
        var b = Placeholders(translated);
        if (a is null || b is null || !a.SetEquals(b)) return false;
        try { _ = string.Format(CultureInfo.InvariantCulture, translated, Enumerable.Range(0, (a.Count == 0 ? -1 : a.Max()) + 1).Select(i => (object)i).ToArray()); }
        catch (FormatException) { return false; }
        return true;
    }

    private static HashSet<int>? Placeholders(string text)
    {
        var set = new HashSet<int>();
        foreach (Match m in Regex.Matches(text, @"\{(\d+)(?:[,:][^}]*)?\}")) set.Add(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));
        return set;
    }

    /// <summary>Traductions d'une langue : le fichier chargé pour essai s'il existe, sinon celui livré avec TwinPanel.</summary>
    public static Dictionary<string, string>? Load(string code) => LoadLocal(code) ?? LoadResource(code);

    /// <summary>Fichier livré avec TwinPanel (nettoyé, sauf l'anglais qui sert de référence).</summary>
    public static Dictionary<string, string>? LoadResource(string code)
    {
        using var stream = typeof(L).Assembly.GetManifestResourceStream(ResourcePrefix + code + ResourceSuffix);
        if (stream is null) return null;
        var raw = JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? [];
        return code == English ? raw : Clean(raw, LoadEnglish());
    }

    public static string? LocalPath(string code) => LocalDirectory is { } dir ? Path.Combine(dir, code + ResourceSuffix) : null;

    private static Dictionary<string, string>? LoadLocal(string code)
    {
        if (code is French or English || LocalPath(code) is not { } path || !File.Exists(path)) return null;
        try { return Clean(JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? [], LoadEnglish()); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    private static HashSet<string> LocalCodes()
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        if (LocalDirectory is not { } dir || !Directory.Exists(dir)) return set;
        try
        {
            foreach (var f in Directory.EnumerateFiles(dir, "*" + ResourceSuffix))
                if (Path.GetFileNameWithoutExtension(f) is { } code && IsValidCode(code) && code is not (French or English)) set.Add(code);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return set;
    }

    private static CultureInfo? TryCulture(string code)
    {
        try
        {
            var c = CultureInfo.GetCultureInfo(code);
            // Sans les données des langues (mode « invariant »), toute culture inconnue est acceptée sans nom : refusée.
            return c.EnglishName.StartsWith("Unknown", StringComparison.Ordinal) || c.ThreeLetterISOLanguageName.Length == 0 ? null : c;
        }
        catch (CultureNotFoundException) { return null; }
    }
}
