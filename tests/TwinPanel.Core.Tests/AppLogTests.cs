// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using TwinPanel.Core.Diagnostics;

namespace TwinPanel.Core.Tests;

/// <summary>Journal de fonctionnement : jamais de donnée personnelle, 60 jours et 50 Mo au plus, détail seulement en dépannage.</summary>
public class AppLogTests
{
    private static readonly LogScrubber Scrubber = new();

    [Theory]
    [InlineData(@"Accès refusé : D:\Photos\Artiste Exemple\concert.jpg", "Accès refusé : <chemin>")]
    [InlineData(@"Could not find file 'C:\Users\utilisateur\Documents\notes secrètes.txt'.", "Could not find file '<chemin>'.")]
    [InlineData("Dossier « /media/Artiste Exemple/2024 » introuvable", "Dossier «<chemin>» introuvable")]
    [InlineData("No such file /home/utilisateur/films/a.mkv", "No such file <chemin>")]
    [InlineData(@"Partage \\nas\musique\album inaccessible", "Partage <chemin>")]
    [InlineData("sftp://serveur-test/media/x refusé", "<adresse> refusé")]
    [InlineData("Connexion à 192.168.0.10:22 refusée", "Connexion à <adresse>:22 refusée")]
    [InlineData("Écrire à admin@exemple.be", "Écrire à <adresse>")]
    public void Paths_and_addresses_never_reach_the_log(string text, string expected)
    {
        Assert.Equal(expected, Scrubber.Scrub(text));
    }

    [Theory]
    [InlineData("F5 / F6 : 3/4 copiés à 12 Mo/s, TCP/IP")]
    [InlineData("Démarrage de TwinPanel 0.8.16 (Windows 10.0.26300, version installée)")]
    [InlineData("Passage terminé en 1,2 s : 3 fichier(s) copié(s)")]
    public void Ordinary_text_is_kept(string text)
    {
        Assert.Equal(text, Scrubber.Scrub(text));
    }

    [Fact]
    public void Declared_names_are_hidden_but_not_parts_of_other_words()
    {
        var s = new LogScrubber();
        s.Protect("serveur-test", "utilisateur", "ab", null);

        Assert.Equal("Connexion <nom> ouverte par <nom>", s.Scrub("Connexion serveur-test ouverte par Utilisateur"));
        Assert.Equal("ab reste", s.Scrub("ab reste"));        // trop court : ignoré
        Assert.Equal("utilisateurs", s.Scrub("utilisateurs"));    // pas un mot entier
    }

    [Fact]
    public void A_pseudonym_is_stable_and_does_not_show_the_name()
    {
        var a = LogScrubber.Pseudonym("serveur SFTP", "d1f0c2aa-0000-0000-0000-000000000001");

        Assert.Equal(a, LogScrubber.Pseudonym("serveur SFTP", "d1f0c2aa-0000-0000-0000-000000000001"));
        Assert.NotEqual(a, LogScrubber.Pseudonym("serveur SFTP", "autre"));
        Assert.Matches("^serveur SFTP #[0-9a-f]{4}$", a);
    }

    [Fact]
    public void Lines_come_back_in_order_on_one_line_each_without_secrets()
    {
        using var dir = new TempDir();
        var now = new DateTime(2026, 12, 16, 10, 0, 0);
        var log = new AppLogFile(dir.Path, () => now);

        log.Write(LogCategory.Program, LogLevel.Info, "Démarrage");
        now = now.AddSeconds(1);
        log.Write(LogCategory.Connection, LogLevel.Error, "Refus :\r\nD:\\secret\\a.txt\tfin");
        log.Close();

        var all = log.ReadAll();
        Assert.Equal(2, all.Count);
        Assert.Equal((LogCategory.Program, LogLevel.Info, "Démarrage"), (all[0].Category, all[0].Level, all[0].Message));
        Assert.True(all[1].IsError);
        Assert.DoesNotContain("secret", all[1].Message);
        Assert.Equal(2, File.ReadAllLines(log.FileOf(now.Date)).Length); // le retour à la ligne du message n'en crée pas une troisième
    }

    [Fact]
    public void Detail_is_written_only_in_troubleshooting_mode()
    {
        using var dir = new TempDir();
        var log = new AppLogFile(dir.Path, () => new DateTime(2026, 12, 16, 10, 0, 0));

        log.Write(LogCategory.Connection, LogLevel.Detail, "pas noté");
        log.DetailEnabled = true;
        log.Write(LogCategory.Connection, LogLevel.Detail, "noté");
        log.Close();

        Assert.Equal("noté", Assert.Single(log.ReadAll()).Message);
    }

    [Fact]
    public void Days_older_than_60_are_removed_and_today_is_always_kept()
    {
        using var dir = new TempDir();
        var today = new DateTime(2026, 12, 16, 9, 0, 0);
        var log = new AppLogFile(dir.Path, () => today);
        foreach (var daysAgo in new[] { 0, 59, 60, 200 })
            File.WriteAllText(log.FileOf(today.Date.AddDays(-daysAgo)), "2026-01-01 00:00:00.000\tProgram\tInfo\tx\n");

        log.CleanUp(today);

        Assert.True(File.Exists(log.FileOf(today.Date)));
        Assert.True(File.Exists(log.FileOf(today.Date.AddDays(-59))));
        Assert.False(File.Exists(log.FileOf(today.Date.AddDays(-60))));
        Assert.False(File.Exists(log.FileOf(today.Date.AddDays(-200))));
    }

    [Fact]
    public void Above_50_MB_the_oldest_days_go_first()
    {
        using var dir = new TempDir();
        var today = new DateTime(2026, 12, 16, 9, 0, 0);
        var log = new AppLogFile(dir.Path, () => today);
        long big = AppLogFile.MaxBytes / 2 + 1;
        foreach (var daysAgo in new[] { 1, 2, 3 })
            using (var f = File.Create(log.FileOf(today.Date.AddDays(-daysAgo)))) f.SetLength(big);

        log.CleanUp(today);

        Assert.True(File.Exists(log.FileOf(today.Date.AddDays(-1))));
        Assert.False(File.Exists(log.FileOf(today.Date.AddDays(-2))));
        Assert.False(File.Exists(log.FileOf(today.Date.AddDays(-3))));
    }

    [Theory]
    [InlineData("pas une ligne")]
    [InlineData("2026-12-16 10:00:00.000\tInconnu\tInfo\tx")]
    [InlineData("2026-12-16 10:00:00.000\tProgram\t99\tx")]
    public void Damaged_lines_are_ignored(string line)
    {
        Assert.Null(AppLogFile.Parse(line));
    }

    [Fact]
    public void A_bug_report_holds_the_version_the_system_and_the_lines()
    {
        var lines = new[] { new LogEntry(new DateTime(2026, 12, 16, 10, 0, 0), LogCategory.Update, LogLevel.Error, "Téléchargement raté") };

        var text = BugReport.Build("0.8.16", "Windows 10.0.26300", lines);
        var url = BugReport.NewIssueUrl("0.8.16", "Windows 10.0.26300", lines, out var complete);

        Assert.Contains("0.8.16", text);
        Assert.Contains("Windows 10.0.26300", text);
        Assert.Contains("Téléchargement raté", text);
        Assert.StartsWith("https://github.com/" + TwinPanel.Core.About.DownloadCount.Repository + "/issues/new?title=", url);
        Assert.True(complete);
        Assert.Contains(Uri.EscapeDataString("Téléchargement raté"), url);
        Assert.DoesNotContain(" ", url);
    }

    [Fact]
    public void A_long_report_keeps_the_newest_lines_within_the_url_limit()
    {
        var lines = Enumerable.Range(0, 300)
            .Select(i => new LogEntry(new DateTime(2026, 12, 16, 10, 0, 0).AddSeconds(i), LogCategory.Connection, LogLevel.Info, $"ligne numéro {i:000} avec un peu de texte"))
            .ToList();

        var url = BugReport.NewIssueUrl("0.8.16", "Windows 10.0.26300", lines, out var complete);

        Assert.False(complete);
        Assert.True(url.Length <= BugReport.MaxUrlLength);
        Assert.Contains(Uri.EscapeDataString("ligne numéro 299"), url);
        Assert.DoesNotContain(Uri.EscapeDataString("ligne numéro 000"), url);
    }

    [Theory]
    [InlineData("Le fichier « photo vacances.jpg » existe déjà", "Le fichier «<nom>» existe déjà")]
    [InlineData("Onglet “Factures 2026” fermé", "Onglet “<nom>” fermé")]
    [InlineData("Access to the path 'budget.xlsx' is denied.", "Access to the path '<nom>' is denied.")]
    [InlineData("Connexion à fe80::1c2d:3e4f:5a6b:7c8d%12 refusée", "Connexion à <adresse> refusée")]
    [InlineData("Serveur 2001:db8:85a3:0:0:8a2e:370:7334 joint", "Serveur <adresse> joint")]
    public void Names_between_quotes_and_ipv6_addresses_are_hidden(string text, string expected)
    {
        Assert.Equal(expected, Scrubber.Scrub(text));
    }

    [Theory]
    [InlineData("Terminé en 10:00:00")]
    [InlineData("l'interface répond de nouveau")]
    public void Times_and_apostrophes_are_kept(string text)
    {
        Assert.Equal(text, Scrubber.Scrub(text));
    }

    [Fact]
    public void An_error_is_described_with_its_origin_and_where_it_happened()
    {
        Exception error;
        try
        {
            try { throw new IOException("disque plein"); }
            catch (IOException inner) { throw new InvalidOperationException("copie impossible", inner); }
        }
        catch (InvalidOperationException ex) { error = ex; }

        var text = AppLog.Describe(error);

        Assert.Contains("System.InvalidOperationException : copie impossible", text);
        Assert.Contains("System.IO.IOException : disque plein", text);
        Assert.Contains(nameof(An_error_is_described_with_its_origin_and_where_it_happened), text); // la pile d'appels
    }

    [Fact]
    public void Ftp_trace_never_shows_names_credentials_or_the_welcome_message()
    {
        var f = new ProtocolTrace.FtpFilter();

        Assert.Equal("< 220 (message d'accueil non noté)", f.Clean("Response: 220 Bienvenue sur le NAS de la famille"));
        Assert.Equal("> USER ***", f.Clean("Command:  USER utilisateur"));
        Assert.Equal("> PASS ***", f.Clean("Command:  PASS secret"));
        Assert.Equal("> TYPE I", f.Clean("Command:  TYPE I"));
        Assert.Equal("> RETR <nom>", f.Clean("Command:  RETR /films/Mon film.mkv"));
        Assert.Equal("< 550 <nom>: No such file", f.Clean("Response: 550 Mon film.mkv: No such file"));
        Assert.Null(f.Clean("-rw-r--r-- 1 utilisateur groupe 1234 Jan 1 secret.txt"));
        Assert.Null(f.Clean(">         GetListing(\"/home/utilisateur\")"));
    }

    [Fact]
    public void Ssh_banner_and_fingerprint_lines_are_never_written()
    {
        Assert.True(ProtocolTrace.IsHiddenSshLine("Received banner: Bienvenue"));
        Assert.True(ProtocolTrace.IsHiddenSshLine("Host key fingerprint SHA256:abc"));
        Assert.False(ProtocolTrace.IsHiddenSshLine("Key exchange algorithm: curve25519-sha256"));
    }

    [Fact]
    public void Only_changed_settings_are_listed_and_never_a_path_or_a_name()
    {
        var settings = new TwinPanel.Core.Settings.AppSettings();
        Assert.Empty(SettingsSummary.Describe(settings));

        settings.Theme = "Dark";
        settings.ShowHidden = true;
        settings.EditorPath = @"C:\Programmes\Éditeur\edit.exe";
        settings.WindowWidth = 1900;
        settings.Appearance.UiScale = 125;
        settings.Shortcuts["CopyFiles"] = "Ctrl+K";

        var lines = SettingsSummary.Describe(settings);

        Assert.Contains("Theme = Dark", lines);
        Assert.Contains("ShowHidden = True", lines);
        Assert.Contains("Appearance.UiScale = 125", lines);
        Assert.Contains(lines, l => l.StartsWith("Shortcuts : 1", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.Contains("Editor", StringComparison.Ordinal) || l.Contains("Window", StringComparison.Ordinal));
    }

    [Fact]
    public void The_github_form_has_every_section_and_the_environment()
    {
        var info = new BugReportInfo("0.8.16", "Windows 10.0.26300, X64", [("Installation", "portable"), ("Langue", "fr")], ["Theme = Dark"]);
        var lines = new[] { new LogEntry(new DateTime(2026, 12, 16, 10, 0, 0), LogCategory.Connection, LogLevel.Error, "serveur SFTP #3fa2 : connexion refusée") };

        var text = BugReport.Build(info, lines);

        foreach (var section in new[] { "### Résumé", "### Étapes pour reproduire", "### Résultat obtenu", "### Résultat attendu", "### Fréquence",
                     "### Environnement", "### Réglages modifiés", "### Journal de fonctionnement", "### Vérification" })
            Assert.Contains(section, text);
        Assert.Contains("| Installation | portable |", text);
        Assert.Contains("Theme = Dark", text);
        Assert.Contains("<details>", text);
        Assert.Contains("1 ligne(s), dont 1 erreur(s)", text);
        Assert.Equal("[Bug] TwinPanel 0.8.16 : ", BugReport.Title(info));
    }
}
