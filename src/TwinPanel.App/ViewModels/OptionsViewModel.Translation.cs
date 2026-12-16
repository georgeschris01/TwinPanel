// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TwinPanel.Core.Diagnostics;
using TwinPanel.Core.Localization;

namespace TwinPanel.App.ViewModels;

/// <summary>
/// Options → Affichage → Langue : les langues proposées (avec leur part traduite) et « Traduire TwinPanel »
/// (choix A1 B1 C1 D1 E1 du 16/12/2026) : créer le classeur de traduction, le charger pour l'essayer, le retirer.
/// Une traduction chargée reste sur ce PC (dossier « traductions ») ; elle n'est ajoutée à TwinPanel que par son auteur.
/// </summary>
public partial class OptionsViewModel
{
    [ObservableProperty] private IReadOnlyList<Choice<string>> _languages = BuildLanguages();
    [ObservableProperty] private bool _hasLocalTranslations = L.Available().Any(l => l.Local);
    [ObservableProperty] private Choice<string>? _translationLanguage;

    public string TranslationHelp => L.T("1. Choisis la langue et crée le fichier de traduction (un classeur Excel, qui s'ouvre aussi dans LibreOffice ou Google Sheets). 2. Remplis la colonne « Traduction » ; le français et l'anglais servent de modèle. Garde tels quels les repères entre accolades, comme {0} ou {1:0.0}, et le texte entre « » s'il désigne un bouton. 3. Charge le fichier pour voir le résultat dans TwinPanel. 4. Envoie-le en pièce jointe d'une « Issue » sur la page GitHub de TwinPanel : il sera ajouté dans une prochaine version, et tu figureras d'office parmi les aidants, dans TwinPanel (« À propos ») et sur la page GitHub. Un fichier à moitié rempli est utile aussi : les textes manquants s'affichent en anglais.");

    /// <summary>Toutes les langues qu'on peut traduire (sauf le français et l'anglais), écrites dans leur propre langue.</summary>
    public IReadOnlyList<Choice<string>> TranslationLanguages { get; } = BuildTranslationLanguages();

    /// <summary>Les noms des langues restent écrits dans leur propre langue, pour qu'on retrouve toujours la sienne.</summary>
    private static IReadOnlyList<Choice<string>> BuildLanguages()
    {
        var list = new List<Choice<string>> { new(string.Empty, L.T("Automatique (langue du système)")) };
        foreach (var lang in L.Available())
        {
            var label = lang.NativeName;
            if (lang.Percent < 100) label += $" — {lang.Percent} %";
            if (lang.Local) label += L.T(" (traduction en essai)");
            list.Add(new Choice<string>(lang.Code, label));
        }
        return list;
    }

    private static IReadOnlyList<Choice<string>> BuildTranslationLanguages()
    {
        var codes = CultureInfo.GetCultures(CultureTypes.NeutralCultures).Select(c => c.Name)
            .Concat(["pt-BR", "zh-CN", "zh-TW", "es-MX", "fr-CA"])
            .Where(c => c is not (L.French or L.English) && L.IsValidCode(c))
            .Distinct(StringComparer.Ordinal);
        return codes.Select(c => new Choice<string>(c, $"{L.NativeName(c)} ({c})"))
                    .OrderBy(c => c.Label, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>La langue proposée d'avance : celle du système si TwinPanel ne l'a pas encore, sinon le néerlandais.</summary>
    private Choice<string>? DefaultTranslationLanguage()
    {
        for (var c = CultureInfo.CurrentUICulture; c.Name.Length > 0; c = c.Parent)
            if (TranslationLanguages.FirstOrDefault(l => l.Value == c.Name) is { } found) return found;
        return TranslationLanguages.FirstOrDefault(l => l.Value == "nl") ?? TranslationLanguages.FirstOrDefault();
    }

    [RelayCommand]
    private async Task CreateTranslationFile()
    {
        if (_host is null) return;
        TranslationLanguage ??= DefaultTranslationLanguage();
        if (TranslationLanguage is not { } lang) return;
        var file = await _host.SaveFileAsync(L.T("Créer le fichier de traduction"), TranslationWorkbook.SuggestedFileName(lang.Value));
        if (file is null) return;
        try
        {
            // Une traduction déjà commencée (livrée ou en essai) est reprise : on la complète au lieu de repartir de zéro.
            TranslationWorkbook.Write(file, lang.Value, L.LoadEnglish(), L.Load(lang.Value));
            Message = L.F("Fichier créé : {0}. Remplis la colonne « Traduction », puis « Charger une traduction pour l'essayer… ».", Path.GetFileName(file));
            AppLog.Info(LogCategory.Program, L.F("Fichier de traduction créé ({0})", lang.Value));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowErrorAsync(L.T("Traduction"), ex.Message);
        }
    }

    [RelayCommand]
    private async Task LoadTranslationFile()
    {
        if (_host is null) return;
        var file = await _host.PickFileAsync(L.T("Charger une traduction (.xlsx ou .json)"), programs: false);
        if (file is null) return;
        try
        {
            var (code, raw) = TranslationWorkbook.Read(file);
            if (code is null || code is L.French or L.English)
            {
                await _dialogs.ShowErrorAsync(L.T("Traduction"), L.T("La langue de ce fichier est introuvable. Dans un classeur créé par TwinPanel, l'en-tête de la troisième colonne doit garder son code entre parenthèses, par exemple « (nl — Nederlands) »."));
                return;
            }
            var english = L.LoadEnglish();
            var texts = L.Clean(raw, english);
            int refused = raw.Count(kv => !string.IsNullOrWhiteSpace(kv.Value) && english.ContainsKey(kv.Key)) - texts.Count;
            if (texts.Count == 0)
            {
                await _dialogs.ShowErrorAsync(L.T("Traduction"), L.T("Ce fichier ne contient encore aucune traduction utilisable : remplis la colonne « Traduction »."));
                return;
            }
            var target = L.LocalPath(code) ?? throw new IOException(L.T("Le dossier des traductions est introuvable."));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            await File.WriteAllTextAsync(target, JsonSerializer.Serialize(texts, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
            Languages = BuildLanguages();
            HasLocalTranslations = true;
            Language = Languages.FirstOrDefault(l => l.Value == code) ?? Languages[0];
            int percent = L.Percent(texts, english);
            Message = refused > 0
                ? L.F("Traduction « {0} » chargée : {1} % des textes. {2} texte(s) écarté(s), car leurs repères entre accolades ne correspondent pas au français. Clique sur OK, puis redémarre TwinPanel pour la voir.", L.NativeName(code), percent, refused)
                : L.F("Traduction « {0} » chargée : {1} % des textes. Clique sur OK, puis redémarre TwinPanel pour la voir.", L.NativeName(code), percent);
            AppLog.Info(LogCategory.Program, L.F("Traduction en essai chargée ({0}, {1} %, {2} écarté(s))", code, percent, refused));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or System.Xml.XmlException)
        {
            await _dialogs.ShowErrorAsync(L.T("Traduction"), L.F("Ce fichier n'a pas pu être lu : {0}", ex.Message));
        }
    }

    [RelayCommand]
    private async Task RemoveLocalTranslations()
    {
        if (!await _dialogs.ConfirmAsync(L.T("Traduction"), L.T("Retirer de ce PC les traductions chargées pour essai ? Les langues livrées avec TwinPanel restent.")))
            return;
        foreach (var lang in L.Available().Where(l => l.Local))
            if (L.LocalPath(lang.Code) is { } path)
                try { File.Delete(path); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Message = ex.Message; }
        var current = Language?.Value;
        Languages = BuildLanguages();
        HasLocalTranslations = L.Available().Any(l => l.Local);
        Language = Languages.FirstOrDefault(l => l.Value == current) ?? Languages[0];
    }
}
