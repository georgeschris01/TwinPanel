// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using System.Globalization;
using System.IO.Compression;
using TwinPanel.Core.Localization;

namespace TwinPanel.Core.Tests;

/// <summary>Autres langues : fichiers livrés sains, textes abîmés écartés, classeur des traducteurs écrit et relu.</summary>
public class TranslationTests
{
    private static readonly Dictionary<string, string> English = new()
    {
        ["Copier"] = "Copy",
        ["{0} fichier(s) copié(s) en {1:0.0} s"] = "{0} file(s) copied in {1:0.0} s",
        [" (préversion)"] = " (pre-release)",
        ["Ligne 1\nLigne 2 & <fin>"] = "Line 1\nLine 2 & <end>",
    };

    [Fact]
    public void A_translation_with_broken_placeholders_is_left_out()
    {
        var texts = L.Clean(new Dictionary<string, string>
        {
            ["Copier"] = "Kopiëren",
            ["{0} fichier(s) copié(s) en {1:0.0} s"] = "{0} bestand(en) gekopieerd",          // {1} perdu
            ["Inconnu de TwinPanel"] = "Onbekend",
            [" (préversion)"] = "(voorversie)",                                                  // espace du début remis
        }, English);

        Assert.Equal("Kopiëren", texts["Copier"]);
        Assert.False(texts.ContainsKey("{0} fichier(s) copié(s) en {1:0.0} s"));
        Assert.False(texts.ContainsKey("Inconnu de TwinPanel"));
        Assert.Equal(" (voorversie)", texts[" (préversion)"]);
        Assert.Equal(50, L.Percent(texts, English));
    }

    [Theory]
    [InlineData("{0} copié en {1:0.0} s", "{1:0.0} s: {0} gekopieerd", true)]   // l'ordre peut changer
    [InlineData("{0} copié", "{0} {1} gekopieerd", false)]                       // un repère en trop
    [InlineData("{0} copié", "{0 gekopieerd", false)]                             // accolade mal fermée
    [InlineData("Copier", "Kopiëren", true)]
    public void Placeholders_must_match_the_french(string french, string translated, bool ok)
    {
        Assert.Equal(ok, L.SamePlaceholders(french, translated));
    }

    [Fact]
    public void The_system_language_is_used_when_available_otherwise_english()
    {
        Assert.Equal(L.French, L.Resolve(null, CultureInfo.GetCultureInfo("fr-BE")));
        Assert.Equal(L.English, L.Resolve(null, CultureInfo.GetCultureInfo("en-US")));
        Assert.Equal(L.English, L.Resolve("", CultureInfo.GetCultureInfo("ja-JP")));
        Assert.Equal(L.French, L.Resolve(L.French, CultureInfo.GetCultureInfo("en-US")));
        Assert.Equal(L.English, L.Resolve("xx", CultureInfo.GetCultureInfo("ja-JP"))); // langue disparue
    }

    [Theory]
    [InlineData("nl", true)]
    [InlineData("pt-BR", true)]
    [InlineData("NL", false)]
    [InlineData("../en", false)]
    [InlineData("", false)]
    public void Only_real_language_codes_are_accepted(string code, bool ok)
    {
        Assert.Equal(ok, L.IsValidCode(code));
    }

    [Fact]
    public void The_translator_workbook_comes_back_with_its_language_and_texts()
    {
        var path = Path.Combine(Path.GetTempPath(), $"twinpanel-test-{Guid.NewGuid():N}.xlsx");
        try
        {
            TranslationWorkbook.Write(path, "nl", English, new Dictionary<string, string> { ["Copier"] = "Kopiëren" });

            using (var zip = ZipFile.OpenRead(path))
                Assert.NotNull(zip.GetEntry("xl/worksheets/sheet1.xml"));
            var (code, texts) = TranslationWorkbook.Read(path);

            Assert.Equal("nl", code);
            Assert.Equal("Kopiëren", texts["Copier"]);
            Assert.False(texts.ContainsKey(" (préversion)")); // pas encore traduit : vide, donc absent
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Text_with_line_breaks_and_xml_characters_survives_the_workbook()
    {
        var path = Path.Combine(Path.GetTempPath(), $"twinpanel-test-{Guid.NewGuid():N}.xlsx");
        try
        {
            var key = "Ligne 1\nLigne 2 & <fin>";
            TranslationWorkbook.Write(path, "de", English, new Dictionary<string, string> { [key] = "Zeile 1\nZeile 2 & <Ende>" });
            var (_, texts) = TranslationWorkbook.Read(path);
            Assert.Equal("Zeile 1\nZeile 2 & <Ende>", texts[key]);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData("Traduction / Translation (nl — Nederlands)", "nl")]
    [InlineData("Traduction (pt-BR — Português)", "pt-BR")]
    [InlineData("Traduction", null)]
    public void The_language_code_is_read_from_the_header(string header, string? code)
    {
        Assert.Equal(code, TranslationWorkbook.CodeFromHeader(header));
    }

    /// <summary>Chaque langue livrée avec TwinPanel : code valable, et aucun texte inconnu ni abîmé (ils seraient écartés en silence).</summary>
    [Fact]
    public void Every_shipped_language_file_is_clean()
    {
        var english = L.LoadEnglish();
        var problems = new List<string>();
        foreach (var name in typeof(L).Assembly.GetManifestResourceNames())
        {
            const string prefix = "TwinPanel.Core.Localization.";
            if (!name.StartsWith(prefix, StringComparison.Ordinal) || !name.EndsWith(".json", StringComparison.Ordinal)) continue;
            var code = name[prefix.Length..^".json".Length];
            if (code == L.English) continue;
            if (!L.IsValidCode(code)) { problems.Add($"{code} : code de langue inconnu"); continue; }
            using var stream = typeof(L).Assembly.GetManifestResourceStream(name)!;
            var raw = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? [];
            foreach (var (key, value) in raw)
            {
                if (!english.ContainsKey(key)) problems.Add($"{code} : texte inconnu « {key} »");
                else if (!string.IsNullOrWhiteSpace(value) && !L.SamePlaceholders(key, value)) problems.Add($"{code} : repères différents dans « {key} »");
            }
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void French_and_english_are_always_offered_first()
    {
        var langs = L.Available();
        Assert.Equal(L.French, langs[0].Code);
        Assert.Equal(L.English, langs[1].Code);
        Assert.All(langs, l => Assert.InRange(l.Percent, 0, 100));
    }

    [Fact]
    public void Helpers_are_named_with_what_they_did_and_their_language_is_shipped()
    {
        var text = TwinPanel.Core.About.Helpers.AboutText([new("Pseudo", TwinPanel.Core.About.HelpKind.Translation, "nl"), new("Autre", TwinPanel.Core.About.HelpKind.Other)]);
        Assert.Contains("Pseudo (traduction : Nederlands)", text);
        Assert.Contains("Autre", text);
        Assert.Contains("Options", TwinPanel.Core.About.Helpers.AboutText([])); // personne : invitation à aider

        // Chaque traducteur cité a sa langue dans TwinPanel, et aucun nom n'est une adresse e-mail.
        var shipped = L.Available().Where(l => !l.Local).Select(l => l.Code).ToHashSet();
        foreach (var h in TwinPanel.Core.About.Helpers.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(h.Name));
            Assert.DoesNotContain("@", h.Name);
            if (h.Kind == TwinPanel.Core.About.HelpKind.Translation) Assert.Contains(h.Language!, shipped);
        }
    }
}
