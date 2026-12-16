// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using System.Text;

namespace TwinPanel.Core.Diagnostics;

/// <summary>Ce que le rapport dit de TwinPanel et du PC : version, système, environnement, réglages modifiés.</summary>
public sealed record BugReportInfo(string Version, string System, IReadOnlyList<(string Label, string Value)> Environment, IReadOnlyList<string> ChangedSettings)
{
    public BugReportInfo(string version, string system) : this(version, system, [], []) { }
}

/// <summary>
/// « Signaler un bug… » : une fiche complète, dans la langue de TwinPanel, prête sur la page « New issue » de GitHub
/// (résumé, étapes, résultat obtenu et attendu, fréquence, environnement, réglages modifiés, journal replié).
/// Rien n'est envoyé par TwinPanel : l'utilisateur relit, complète et envoie lui-même.
/// </summary>
public static class BugReport
{
    /// <summary>Au plus autant de lignes de journal dans un rapport (les plus récentes).</summary>
    public const int MaxLines = 300;

    /// <summary>Longueur sûre d'une adresse de GitHub (au-delà d'environ 8 000 caractères, la page est refusée).</summary>
    public const int MaxUrlLength = 6000;

    public static string Title(BugReportInfo info) => L.F("[Bug] TwinPanel {0} : ", info.Version);

    /// <summary>La fiche complète (copiée dans le presse-papiers).</summary>
    public static string Build(BugReportInfo info, IEnumerable<LogEntry> lines)
    {
        var list = Newest(lines.ToList());
        return Body(info, list, list.Count, note: null);
    }

    public static string Build(string version, string system, IEnumerable<LogEntry> lines) => Build(new BugReportInfo(version, system), lines);

    /// <summary>
    /// Page « New issue » avec le titre et la fiche déjà remplis. Si elle est trop longue pour l'adresse,
    /// seules les lignes de journal les plus récentes y sont, et <c>complete</c> est faux (la fiche complète est à coller).
    /// </summary>
    public static string NewIssueUrl(BugReportInfo info, IReadOnlyList<LogEntry> lines, out bool complete)
    {
        var all = Newest(lines);
        complete = true;
        var url = Url(info, Body(info, all, all.Count, note: null));
        if (url.Length <= MaxUrlLength) return url;

        complete = false;
        var note = L.T("Journal raccourci : seules les dernières lignes sont ici. Le rapport complet est dans le presse-papiers : remplacez toute cette fiche en le collant avec Ctrl+V, avant de la remplir.");
        int low = 0, high = all.Count;
        while (low < high)
        {
            int mid = (low + high + 1) / 2;
            if (Url(info, Body(info, all.Skip(all.Count - mid).ToList(), all.Count, note)).Length <= MaxUrlLength) low = mid;
            else high = mid - 1;
        }
        return Url(info, Body(info, all.Skip(all.Count - low).ToList(), all.Count, note));
    }

    public static string NewIssueUrl(string version, string system, IReadOnlyList<LogEntry> lines, out bool complete) =>
        NewIssueUrl(new BugReportInfo(version, system), lines, out complete);

    private static List<LogEntry> Newest(IReadOnlyList<LogEntry> lines) =>
        lines.Count > MaxLines ? lines.Skip(lines.Count - MaxLines).ToList() : lines.ToList();

    private static string Url(BugReportInfo info, string body) =>
        $"https://github.com/{About.DownloadCount.Repository}/issues/new?title={Uri.EscapeDataString(Title(info))}&body={Uri.EscapeDataString(body)}";

    private static string Body(BugReportInfo info, IReadOnlyList<LogEntry> lines, int total, string? note)
    {
        var b = new StringBuilder();
        void Section(string title, string? hint = null)
        {
            b.Append("### ").AppendLine(title);
            if (hint is not null) b.Append("<!-- ").Append(hint).AppendLine(" -->");
        }

        Section(L.T("Résumé"), L.T("En une ou deux phrases : quel est le problème ?"));
        b.AppendLine().AppendLine();

        Section(L.T("Étapes pour reproduire"), L.T("Ce que vous avez fait, dans l'ordre, pour que le problème arrive."));
        b.AppendLine("1. ").AppendLine("2. ").AppendLine("3. ").AppendLine();

        Section(L.T("Résultat obtenu"), L.T("Ce qui s'est passé (message affiché, fenêtre figée, fichier manquant…)."));
        b.AppendLine().AppendLine();

        Section(L.T("Résultat attendu"), L.T("Ce qui aurait dû se passer."));
        b.AppendLine().AppendLine();

        Section(L.T("Fréquence"), L.T("Cochez une case en mettant un x entre les crochets : [x]"));
        b.Append("- [ ] ").AppendLine(L.T("À chaque fois"));
        b.Append("- [ ] ").AppendLine(L.T("Parfois"));
        b.Append("- [ ] ").AppendLine(L.T("Une seule fois pour l'instant"));
        b.AppendLine();

        Section(L.T("Environnement"));
        b.Append("| ").Append(L.T("Élément")).Append(" | ").Append(L.T("Valeur")).AppendLine(" |");
        b.AppendLine("|---|---|");
        b.Append("| ").Append(L.T("Version")).Append(" | TwinPanel ").Append(Cell(info.Version)).AppendLine(" |");
        b.Append("| ").Append(L.T("Système")).Append(" | ").Append(Cell(info.System)).AppendLine(" |");
        foreach (var (label, value) in info.Environment) b.Append("| ").Append(Cell(label)).Append(" | ").Append(Cell(value)).AppendLine(" |");
        b.AppendLine();

        Section(L.T("Réglages modifiés"));
        if (info.ChangedSettings.Count == 0) b.AppendLine(L.T("Aucun : réglages d'origine."));
        else
        {
            b.Append("<details><summary>").Append(L.F("{0} réglage(s) différent(s) des réglages d'origine", info.ChangedSettings.Count)).AppendLine("</summary>").AppendLine();
            b.AppendLine("```");
            foreach (var s in info.ChangedSettings) b.AppendLine(s);
            b.AppendLine("```").AppendLine("</details>");
        }
        b.AppendLine();

        Section(L.T("Journal de fonctionnement"));
        if (note is not null) b.AppendLine("> " + note).AppendLine();
        if (lines.Count == 0) b.AppendLine(L.T("Aucune ligne."));
        else
        {
            int errors = lines.Count(l => l.IsError);
            b.Append("<details><summary>").Append(L.F("{0} ligne(s), dont {1} erreur(s)", lines.Count, errors));
            if (total > lines.Count) b.Append(L.F(" (les {0} plus récentes sur {1})", lines.Count, total));
            b.AppendLine("</summary>").AppendLine();
            b.AppendLine("```");
            foreach (var e in lines) b.AppendLine(AppLogFile.Format(e));
            b.AppendLine("```").AppendLine("</details>");
        }
        b.AppendLine();

        Section(L.T("Vérification"));
        b.Append("- [ ] ").AppendLine(L.T("J'ai relu cette fiche : elle ne contient rien que je ne veux pas rendre public (une Issue est visible par tous)."));
        b.AppendLine();
        b.Append("<sub>").Append(L.T("Fiche préparée par TwinPanel (≡ → Aide → Journal de fonctionnement). Aucun chemin, nom de fichier, nom de serveur ni mot de passe n'est écrit dans le journal.")).AppendLine("</sub>");
        return b.ToString();
    }

    /// <summary>Une valeur dans un tableau Markdown : sans « | » ni retour à la ligne.</summary>
    private static string Cell(string text) => text.Replace("|", "/").Replace("\r", " ").Replace("\n", " ");
}
