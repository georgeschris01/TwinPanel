// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace TwinPanel.Core.Diagnostics;

/// <summary>Partie du programme d'où vient une ligne (valeur enregistrée : ne jamais renommer).</summary>
public enum LogCategory { Program, Connection, Update, AutoSync, Operation }

/// <summary>Sorte de ligne (valeur enregistrée : ne jamais renommer). Detail : seulement en mode dépannage.</summary>
public enum LogLevel { Info, Error, Detail }

public sealed record LogEntry(DateTime Time, LogCategory Category, LogLevel Level, string Message)
{
    public bool IsError => Level == LogLevel.Error;
}

/// <summary>
/// Journal de fonctionnement (choix de Christophe du 16/12/2026) : un fichier par jour dans « journaux » à côté des réglages,
/// gardé 60 jours et 50 Mo au plus. L'essentiel est toujours noté ; le détail technique seulement en mode dépannage,
/// qui s'arrête à la fermeture. Aucune donnée personnelle : chaque ligne passe par <see cref="LogScrubber"/>
/// (chemins, adresses, noms de serveurs et de comptes remplacés), et jamais de mot de passe.
/// </summary>
public sealed class AppLogFile
{
    public const int KeepDays = 60;
    public const long MaxBytes = 50L * 1024 * 1024;
    private const string Prefix = "twinpanel-";
    private const string Extension = ".log";

    private readonly object _gate = new();
    private readonly Func<DateTime> _now;
    private StreamWriter? _writer;
    private DateTime _writerDay;
    private bool _detailCut;

    public AppLogFile(string directory, Func<DateTime>? now = null)
    {
        Directory = directory;
        _now = now ?? (() => DateTime.Now);
    }

    public string Directory { get; }

    /// <summary>Mode dépannage : le détail technique est noté aussi. Jamais enregistré (repart éteint au démarrage).</summary>
    public bool DetailEnabled { get; set; }

    public LogScrubber Scrubber { get; } = new();

    /// <summary>Une ligne vient d'être écrite (la fenêtre du journal se met à jour).</summary>
    public event Action<LogEntry>? Written;

    public void Write(LogCategory category, LogLevel level, string message)
    {
        if (level == LogLevel.Detail && !DetailEnabled) return;
        try
        {
            LogEntry entry;
            lock (_gate)
            {
                var now = _now();
                var writer = WriterFor(now);
                if (level == LogLevel.Detail && _detailCut) return;
                if (level == LogLevel.Detail && writer.BaseStream.Length > MaxBytes / 2)
                {
                    // Un seul jour ne prend jamais tout : au-delà de la moitié de la limite, le détail s'arrête pour la journée.
                    _detailCut = true;
                    level = LogLevel.Info;
                    message = L.T("Taille limite atteinte : le détail technique n'est plus noté aujourd'hui.");
                }
                entry = new LogEntry(now, category, level, OneLine(Scrubber.Scrub(message)));
                writer.WriteLine(Format(entry));
            }
            Written?.Invoke(entry);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ObjectDisposedException) { /* le journal ne bloque jamais rien */ }
    }

    private StreamWriter WriterFor(DateTime now)
    {
        if (_writer is not null && _writerDay == now.Date) return _writer;
        _writer?.Dispose();
        System.IO.Directory.CreateDirectory(Directory);
        _writerDay = now.Date;
        _detailCut = false;
        CleanUp(now);
        var stream = new FileStream(FileOf(now.Date), FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        _writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
        return _writer;
    }

    public string FileOf(DateTime day) => Path.Combine(Directory, Prefix + day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + Extension);

    /// <summary>Plus de 60 jours, ou plus de 50 Mo en tout : les plus anciens jours partent (jamais celui d'aujourd'hui).</summary>
    public void CleanUp(DateTime now)
    {
        var files = Files().OrderBy(f => f.Day).ToList();
        foreach (var f in files.Where(f => f.Day < now.Date.AddDays(-(KeepDays - 1))).ToList())
        {
            TryDelete(f.Path);
            files.Remove(f);
        }
        long total = files.Sum(f => Length(f.Path));
        foreach (var f in files.Where(f => f.Day < now.Date))
        {
            if (total <= MaxBytes) break;
            total -= Length(f.Path);
            TryDelete(f.Path);
        }
    }

    /// <summary>Toutes les lignes gardées, la plus ancienne d'abord (lignes abîmées ignorées).</summary>
    public IReadOnlyList<LogEntry> ReadAll()
    {
        var list = new List<LogEntry>();
        foreach (var (path, _) in Files().OrderBy(f => f.Day))
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream, Encoding.UTF8);
                while (reader.ReadLine() is { } line)
                    if (Parse(line) is { } entry) list.Add(entry);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return list;
    }

    private IEnumerable<(string Path, DateTime Day)> Files()
    {
        if (!System.IO.Directory.Exists(Directory)) yield break;
        foreach (var path in System.IO.Directory.EnumerateFiles(Directory, Prefix + "*" + Extension))
        {
            var name = Path.GetFileNameWithoutExtension(path)[Prefix.Length..];
            if (DateTime.TryParseExact(name, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
                yield return (path, day);
        }
    }

    /// <summary>« 2026-12-16 10:22:33.123 → Connection → Info → texte » (tabulations), lisible dans le Bloc-notes.</summary>
    public static string Format(LogEntry e) =>
        $"{e.Time.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)}\t{e.Category}\t{e.Level}\t{e.Message}";

    public static LogEntry? Parse(string line)
    {
        var parts = line.Split('\t', 4);
        if (parts.Length != 4
            || !DateTime.TryParseExact(parts[0], "yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            || !Enum.TryParse<LogCategory>(parts[1], out var category) || !Enum.IsDefined(category)
            || !Enum.TryParse<LogLevel>(parts[2], out var level) || !Enum.IsDefined(level))
            return null;
        return new LogEntry(time, category, level, parts[3]);
    }

    private static string OneLine(string text) => text.Replace("\r\n", " ⏎ ").Replace("\n", " ⏎ ").Replace('\r', ' ').Replace('\t', ' ').Trim();

    private static long Length(string path)
    {
        try { return new FileInfo(path).Length; } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return 0; }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public void Close()
    {
        lock (_gate)
        {
            _writer?.Dispose();
            _writer = null;
        }
    }
}

/// <summary>
/// Retire d'un texte ce qui pourrait être personnel : chemins (PC, partages, serveurs), adresses (URL, IP, e-mail),
/// et les noms déclarés (connexions, serveurs, comptes, nom de l'utilisateur et du PC). Mieux vaut trop enlever que pas assez.
/// </summary>
public sealed class LogScrubber
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(200);
    // Texte entre guillemets qui contient un séparateur de chemin : tout le contenu est un chemin.
    private static readonly Regex Quoted = new(@"(?<open>[«""'‘“])(?<inner>[^«»""'‘’“”\r\n]*[\\/][^«»""'‘’“”\r\n]*)(?<close>[»""'’”])", RegexOptions.Compiled, Timeout);
    // Tout autre texte entre guillemets « », “ ” ou " " : un nom choisi par l'utilisateur (fichier, dossier, onglet…).
    private static readonly Regex QuotedName = new(@"(?<open>«\u00A0?|“|"")(?<inner>[^«»“”""\r\n]{1,300})(?<close>\u00A0?»|”|"")", RegexOptions.Compiled, Timeout);
    // Nom de fichier entre apostrophes, comme dans les messages d'erreur du système ('photo.jpg').
    private static readonly Regex SingleQuotedFile = new(@"(?<=['‘])[^'‘’\r\n\\/]{1,200}\.[A-Za-z0-9]{1,10}(?=['’])", RegexOptions.Compiled, Timeout);
    private static readonly Regex Url = new(@"\b[a-zA-Z][a-zA-Z0-9+.\-]*://[^\s'""«»<>]*", RegexOptions.Compiled, Timeout);
    private static readonly Regex Email = new(@"\b[\w.+\-]+@[\w\-]+(\.[\w\-]+)+\b", RegexOptions.Compiled, Timeout);
    private static readonly Regex WindowsPath = new(@"(?<![\w])[a-zA-Z]:[\\/][^\t\r\n'""«»<>|?*]*", RegexOptions.Compiled, Timeout);
    private static readonly Regex UncPath = new(@"\\\\[^\\\s'""«»]+\\[^\t\r\n'""«»<>|?*]*", RegexOptions.Compiled, Timeout);
    private static readonly Regex UnixPath = new(@"(?<![\w:./~\-<])(?:~|/)[^\s'""«»<>|/]+(?:/[^\s'""«»<>|/]*)*", RegexOptions.Compiled, Timeout);
    // IPv6 : au moins cinq groupes, ou une forme abrégée avec « :: » (une heure « 10:00:00 » n'en a que trois).
    private static readonly Regex Ipv6 = new(@"(?<![\w:.])(?:(?:[0-9a-fA-F]{1,4}:){4,7}[0-9a-fA-F]{1,4}|(?:[0-9a-fA-F]{1,4}:){1,6}:(?:[0-9a-fA-F]{1,4}(?::[0-9a-fA-F]{1,4}){0,5})?|::(?:[0-9a-fA-F]{1,4}(?::[0-9a-fA-F]{1,4}){0,6}))(?:%\w+)?(?![\w:])", RegexOptions.Compiled, Timeout);
    private static readonly Regex Ipv4 = new(@"(?<![\d.])\d{1,3}(?:\.\d{1,3}){3}(?![\d.])", RegexOptions.Compiled, Timeout);

    private readonly object _gate = new();
    private readonly HashSet<string> _words = new(StringComparer.OrdinalIgnoreCase);
    private Regex? _wordsRegex;

    /// <summary>Noms à ne jamais écrire (nom d'une connexion, serveur, compte…) ; ceux de moins de 3 caractères sont ignorés.</summary>
    public void Protect(params string?[] words)
    {
        lock (_gate)
        {
            bool changed = false;
            foreach (var w in words)
                if (w?.Trim() is { Length: >= 3 } t) changed |= _words.Add(t);
            if (changed)
                _wordsRegex = new Regex(@"(?<![\w])(?:" + string.Join("|", _words.OrderByDescending(w => w.Length).Select(Regex.Escape)) + @")(?![\w])",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Timeout);
        }
    }

    public string Scrub(string? text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        try
        {
            text = Quoted.Replace(text, m => m.Groups["open"].Value + Mark("chemin") + m.Groups["close"].Value);
            text = QuotedName.Replace(text, m => m.Groups["inner"].Value.Trim() is "<chemin>" ? m.Value : m.Groups["open"].Value + Mark("nom") + m.Groups["close"].Value);
            text = SingleQuotedFile.Replace(text, Mark("nom"));
            text = Url.Replace(text, Mark("adresse"));
            text = Email.Replace(text, Mark("adresse"));
            text = UncPath.Replace(text, m => Mark("chemin") + TrailingPunctuation(m.Value));
            text = WindowsPath.Replace(text, m => Mark("chemin") + TrailingPunctuation(m.Value));
            text = UnixPath.Replace(text, Mark("chemin"));
            text = Ipv6.Replace(text, Mark("adresse"));
            text = Ipv4.Replace(text, Mark("adresse"));
            Regex? words;
            lock (_gate) words = _wordsRegex;
            if (words is not null) text = words.Replace(text, Mark("nom"));
            return text;
        }
        catch (RegexMatchTimeoutException)
        {
            return L.T("(texte retiré : il n'a pas pu être vérifié)");
        }
    }

    /// <summary>« &lt;chemin&gt; », « &lt;adresse&gt; », « &lt;nom&gt; » (jamais traduit : même repère dans tous les rapports).</summary>
    private static string Mark(string what) => "<" + what + ">";

    /// <summary>Un chemin non entouré de guillemets s'arrête au texte ; sa ponctuation finale (« . », « ) »…) est gardée.</summary>
    private static string TrailingPunctuation(string match)
    {
        int i = match.Length;
        while (i > 0 && match[i - 1] is '.' or ',' or ';' or ')' or ':' or ' ') i--;
        return match[i..];
    }

    /// <summary>Repère stable et anonyme : « serveur SFTP #3fa2 » (même repère d'un jour à l'autre, impossible de retrouver le nom).</summary>
    public static string Pseudonym(string kind, string identity)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(identity));
        return $"{kind} #{Convert.ToHexString(hash)[..4].ToLowerInvariant()}";
    }
}

/// <summary>Accès au journal de fonctionnement depuis tout le programme ; sans <see cref="Start"/> (tests), rien n'est écrit.</summary>
public static class AppLog
{
    public static AppLogFile? Current { get; private set; }

    public static void Start(string directory) => Current = new AppLogFile(directory);

    public static bool DetailEnabled
    {
        get => Current?.DetailEnabled == true;
        set { if (Current is { } c) c.DetailEnabled = value; }
    }

    public static void Info(LogCategory category, string message) => Current?.Write(category, LogLevel.Info, message);
    public static void Error(LogCategory category, string message) => Current?.Write(category, LogLevel.Error, message);
    public static void Detail(LogCategory category, string message)
    {
        if (DetailEnabled) Current?.Write(category, LogLevel.Detail, message);
    }

    /// <summary>Erreur avec son type et sa pile d'appels (noms de méthodes seulement ; les chemins sont retirés).</summary>
    /// <summary>
    /// Une erreur avec tout son détail, toujours noté (choix B2) : sa sorte, son message, les erreurs d'origine
    /// et l'endroit du code où elle est arrivée (pile d'appels). Les chemins et noms passent par le filtre comme le reste.
    /// </summary>
    public static void Exception(LogCategory category, string what, Exception ex) => Error(category, $"{what} : {Describe(ex)}");

    public static string Describe(Exception ex)
    {
        var text = new StringBuilder();
        var depth = 0;
        for (var e = ex; e is not null && depth < 8; e = e.InnerException, depth++)
        {
            if (depth > 0) text.Append(" ⏎ ").Append(L.T("venant de :")).Append(' ');
            text.Append(e.GetType().FullName).Append(" : ").Append(e.Message);
            if (e is AggregateException { InnerExceptions.Count: > 1 } many)
                text.Append(L.F(" ({0} erreurs ; la première suit)", many.InnerExceptions.Count));
        }
        // La pile de l'erreur d'origine dit où le problème est né ; celle du dessus, par où il est passé.
        var root = ex;
        while (root.InnerException is { } inner) root = inner;
        if (root.StackTrace is { } rootStack) text.Append(" ⏎ ").Append(rootStack.TrimEnd());
        if (!ReferenceEquals(root, ex) && ex.StackTrace is { } stack) text.Append(" ⏎ ").Append(L.T("puis :")).Append(" ⏎ ").Append(stack.TrimEnd());
        return text.ToString();
    }

    public static void Protect(params string?[] words) => Current?.Scrubber.Protect(words);
}
