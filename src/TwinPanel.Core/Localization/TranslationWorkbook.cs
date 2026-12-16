// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace TwinPanel.Core.Localization;

/// <summary>
/// Fichier de traduction pour les traducteurs (choix D1 du 16/12/2026) : un classeur Excel (.xlsx, écrit et relu ici,
/// sans bibliothèque) à trois colonnes : français, anglais, traduction. Il s'ouvre dans Excel, LibreOffice ou Google Sheets,
/// sans souci de séparateur ni d'accents. Le code de la langue est dans l'en-tête de la troisième colonne.
/// Un fichier .json (texte français → traduction) est accepté aussi.
/// </summary>
public static class TranslationWorkbook
{
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace PackageRel = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const long MaxPartBytes = 64L * 1024 * 1024;

    /// <summary>En-tête de la troisième colonne : « Traduction (nl — Nederlands) ».</summary>
    public static string Header(string code) => $"Traduction / Translation ({code} — {L.NativeName(code)})";

    public static string SuggestedFileName(string code) => $"twinpanel-{code}.xlsx";

    /// <summary>Écrit le classeur : chaque texte anglais avec son français, et la traduction déjà faite s'il y en a une.</summary>
    public static void Write(string path, string code, IReadOnlyDictionary<string, string> english, IReadOnlyDictionary<string, string>? existing)
    {
        var rows = new List<string[]> { new[] { "Français (texte d'origine)", "English (reference)", Header(code) } };
        foreach (var (french, en) in english)
            rows.Add([french, en, existing is not null && existing.TryGetValue(french, out var t) ? t : string.Empty]);

        using var file = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var zip = new ZipArchive(file, ZipArchiveMode.Create);
        Part(zip, "[Content_Types].xml", """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
            <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
            <Default Extension="xml" ContentType="application/xml"/>
            <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
            <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
            <Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>
            </Types>
            """);
        Part(zip, "_rels/.rels", """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
            <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>
            </Relationships>
            """);
        Part(zip, "xl/workbook.xml", """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
            <sheets><sheet name="TwinPanel" sheetId="1" r:id="rId1"/></sheets>
            </workbook>
            """);
        Part(zip, "xl/_rels/workbook.xml.rels", """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
            <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>
            <Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>
            </Relationships>
            """);
        // Styles : 0 normal (retour à la ligne), 1 en-tête gras sur fond gris, 2 colonne à remplir sur fond jaune pâle.
        Part(zip, "xl/styles.xml", """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
            <fonts count="2"><font><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="11"/><name val="Calibri"/></font></fonts>
            <fills count="4"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill>
            <fill><patternFill patternType="solid"><fgColor rgb="FFE7E6E6"/></patternFill></fill>
            <fill><patternFill patternType="solid"><fgColor rgb="FFFFF8DC"/></patternFill></fill></fills>
            <borders count="1"><border/></borders>
            <cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
            <cellXfs count="3">
            <xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0" applyAlignment="1"><alignment vertical="top" wrapText="1"/></xf>
            <xf numFmtId="0" fontId="1" fillId="2" borderId="0" xfId="0" applyFont="1" applyFill="1" applyAlignment="1"><alignment vertical="top" wrapText="1"/></xf>
            <xf numFmtId="0" fontId="0" fillId="3" borderId="0" xfId="0" applyFill="1" applyAlignment="1"><alignment vertical="top" wrapText="1"/></xf>
            </cellXfs>
            <cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>
            </styleSheet>
            """);

        var sheet = new StringBuilder();
        sheet.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""").Append('\n');
        sheet.Append("""<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">""");
        // Première ligne figée, pour garder les titres en vue.
        sheet.Append("""<sheetViews><sheetView workbookViewId="0"><pane ySplit="1" topLeftCell="A2" activePane="bottomLeft" state="frozen"/></sheetView></sheetViews>""");
        sheet.Append("""<cols><col min="1" max="1" width="60" customWidth="1"/><col min="2" max="2" width="60" customWidth="1"/><col min="3" max="3" width="70" customWidth="1"/></cols>""");
        sheet.Append("<sheetData>");
        for (int r = 0; r < rows.Count; r++)
        {
            sheet.Append("<row r=\"").Append(r + 1).Append("\">");
            for (int c = 0; c < 3; c++)
            {
                int style = r == 0 ? 1 : c == 2 ? 2 : 0;
                sheet.Append("<c r=\"").Append((char)('A' + c)).Append(r + 1).Append("\" s=\"").Append(style).Append("\" t=\"inlineStr\"><is><t xml:space=\"preserve\">")
                     .Append(Escape(rows[r][c])).Append("</t></is></c>");
            }
            sheet.Append("</row>");
        }
        sheet.Append("</sheetData></worksheet>");
        Part(zip, "xl/worksheets/sheet1.xml", sheet.ToString());
    }

    /// <summary>Relit un fichier de traduction (.xlsx ou .json) : son code de langue et ses traductions (pas encore nettoyées).</summary>
    public static (string? Code, Dictionary<string, string> Texts) Read(string path)
    {
        if (path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            var texts = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? [];
            return (CodeFromName(path), texts);
        }
        var rows = ReadRows(path);
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        string? code = rows.Count > 0 && rows[0].Length > 2 ? CodeFromHeader(rows[0][2]) : null;
        foreach (var row in rows.Skip(1))
            if (row.Length > 2 && row[0].Length > 0 && row[2].Length > 0) result[row[0]] = row[2];
        return (code ?? CodeFromName(path), result);
    }

    /// <summary>« … (nl — Nederlands) » → « nl ».</summary>
    public static string? CodeFromHeader(string header)
    {
        var m = Regex.Match(header, @"\((?<code>[a-z]{2,3}(?:-[A-Z]{2})?)\b");
        return m.Success && L.IsValidCode(m.Groups["code"].Value) ? m.Groups["code"].Value : null;
    }

    private static string? CodeFromName(string path)
    {
        var m = Regex.Match(Path.GetFileNameWithoutExtension(path), @"(?:^|[-_ .])(?<code>[a-z]{2,3}(?:-[A-Z]{2})?)$");
        return m.Success && L.IsValidCode(m.Groups["code"].Value) ? m.Groups["code"].Value : null;
    }

    /// <summary>Lignes de la première feuille (cellules A, B, C…), quelle que soit la façon dont Excel ou LibreOffice l'a enregistrée.</summary>
    private static List<string[]> ReadRows(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        var workbook = Load(zip, "xl/workbook.xml") ?? throw new InvalidDataException(L.T("Ce fichier n'est pas un classeur Excel (.xlsx)."));
        var firstSheet = workbook.Root?.Element(Main + "sheets")?.Elements(Main + "sheet").FirstOrDefault()
                         ?? throw new InvalidDataException(L.T("Ce classeur n'a aucune feuille."));
        var id = (string?)firstSheet.Attribute(Rel + "id");
        var rels = Load(zip, "xl/_rels/workbook.xml.rels");
        var target = rels?.Root?.Elements(PackageRel + "Relationship").FirstOrDefault(r => (string?)r.Attribute("Id") == id)?.Attribute("Target")?.Value
                     ?? "worksheets/sheet1.xml";
        var sheetPath = target.StartsWith('/') ? target.TrimStart('/') : "xl/" + target;
        var sheet = Load(zip, sheetPath) ?? throw new InvalidDataException(L.T("Ce classeur n'a aucune feuille."));

        var shared = Load(zip, "xl/sharedStrings.xml")?.Root?.Elements(Main + "si").Select(TextOf).ToList() ?? [];
        var rows = new List<string[]>();
        foreach (var row in sheet.Descendants(Main + "row"))
        {
            var cells = new List<string>();
            foreach (var c in row.Elements(Main + "c"))
            {
                int column = Column((string?)c.Attribute("r"), cells.Count);
                while (cells.Count < column) cells.Add(string.Empty);
                var type = (string?)c.Attribute("t");
                var value = type switch
                {
                    "s" => int.TryParse(c.Element(Main + "v")?.Value, out var i) && i >= 0 && i < shared.Count ? shared[i] : string.Empty,
                    "inlineStr" => c.Element(Main + "is") is { } inline ? TextOf(inline) : string.Empty,
                    _ => c.Element(Main + "v")?.Value ?? string.Empty,
                };
                if (cells.Count == column) cells.Add(value); else cells[column] = value;
            }
            rows.Add([.. cells]);
        }
        return rows;
    }

    /// <summary>Texte d'une cellule : toutes ses parties (texte mis en forme compris), sans les indications phonétiques.</summary>
    private static string TextOf(XElement e) =>
        string.Concat(e.Descendants(Main + "t").Where(t => t.Parent?.Name != Main + "rPh").Select(t => t.Value)).Replace("\r\n", "\n");

    /// <summary>« C12 » → 2 (colonnes comptées depuis 0) ; sans référence, la suivante.</summary>
    private static int Column(string? reference, int next)
    {
        if (reference is null) return next;
        int col = 0, i = 0;
        for (; i < reference.Length && char.IsAsciiLetter(reference[i]); i++) col = col * 26 + (char.ToUpperInvariant(reference[i]) - 'A' + 1);
        return i == 0 ? next : col - 1;
    }

    private static XDocument? Load(ZipArchive zip, string name)
    {
        var entry = zip.GetEntry(name);
        if (entry is null) return null;
        if (entry.Length > MaxPartBytes) throw new InvalidDataException(L.T("Ce fichier de traduction est trop gros."));
        using var stream = entry.Open();
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        return XDocument.Load(reader);
    }

    private static void Part(ZipArchive zip, string name, string content)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write(content.Replace("\r\n", "\n"));
    }

    /// <summary>Texte pour le XML : caractères spéciaux échappés, caractères interdits retirés.</summary>
    private static string Escape(string text)
    {
        var b = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            if (ch < 0x20 && ch is not ('\t' or '\n' or '\r')) continue;
            b.Append(ch switch { '&' => "&amp;", '<' => "&lt;", '>' => "&gt;", '"' => "&quot;", _ => ch.ToString() });
        }
        return b.ToString();
    }
}
