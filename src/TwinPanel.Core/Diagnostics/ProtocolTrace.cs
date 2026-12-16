// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using System.Diagnostics;
using System.Text.RegularExpressions;
using FluentFTP.Client.BaseClient;
using Microsoft.Extensions.Logging;
using MsLogLevel = Microsoft.Extensions.Logging.LogLevel;

namespace TwinPanel.Core.Diagnostics;

/// <summary>
/// Mode dépannage : le dialogue avec les serveurs (choix A3 et D1 du 16/12/2026), noté dans « Connexions ».
/// SSH / SFTP / SCP : les traces de SSH.NET (chiffrement, identification, raisons d'un refus).
/// FTP : commandes et réponses ; l'argument d'une commande (nom de fichier ou de dossier) n'est jamais écrit,
/// ni le message d'accueil du serveur, ni les listes de fichiers, ni l'identifiant et le mot de passe.
/// WebDAV : la méthode, le code de réponse et la durée, sans l'adresse.
/// Tout passe ensuite par le filtre du journal (chemins, adresses, noms protégés).
/// </summary>
public static class ProtocolTrace
{
    private static int _sshInstalled;

    /// <summary>Branche les traces de SSH.NET (une fois, au démarrage).</summary>
    public static void InstallSsh()
    {
        if (Interlocked.Exchange(ref _sshInstalled, 1) == 1) return;
        Renci.SshNet.SshNetLoggingConfiguration.InitializeLogging(new SshLoggerFactory());
    }

    // ---------- SSH ----------

    /// <summary>Lignes jamais notées : message d'accueil (« banner ») et empreinte de la clé du serveur, qui le désignent.</summary>
    public static bool IsHiddenSshLine(string message) =>
        message.Contains("banner", StringComparison.OrdinalIgnoreCase) || message.Contains("fingerprint", StringComparison.OrdinalIgnoreCase);

    private sealed class SshLoggerFactory : ILoggerFactory
    {
        public ILogger CreateLogger(string categoryName) => new SshLogger();
        public void AddProvider(ILoggerProvider provider) { }
        public void Dispose() { }
    }

    private sealed class SshLogger : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(MsLogLevel logLevel) => logLevel >= MsLogLevel.Debug && AppLog.DetailEnabled;

        public void Log<TState>(MsLogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            var message = formatter(state, exception);
            if (IsHiddenSshLine(message)) return;
            if (exception is not null) message += " : " + exception.GetType().Name + " : " + exception.Message;
            AppLog.Detail(LogCategory.Connection, "SSH : " + message);
        }
    }

    // ---------- FTP ----------

    /// <summary>Branche les traces d'un client FTP. L'hôte, l'identifiant et le mot de passe sont masqués par FluentFTP lui-même.</summary>
    public static void Attach(BaseFtpClient client, string logName)
    {
        client.Config.LogHost = false;
        client.Config.LogUserName = false;
        client.Config.LogPassword = false;
        var filter = new FtpFilter();
        client.LegacyLogger = (level, message) =>
        {
            if (!AppLog.DetailEnabled) return;
            if (filter.Clean(message) is { } line) AppLog.Detail(LogCategory.Connection, $"{logName} : FTP : {line}");
        };
    }

    private static readonly Regex FtpCommand = new(@"^(?<verb>[A-Za-z]{3,5})(?:\s+(?<arg>.+))?$", RegexOptions.Compiled, TimeSpan.FromMilliseconds(200));

    // Commandes dont l'argument est un mot-clé, sans nom choisi par l'utilisateur.
    private static readonly HashSet<string> KeywordCommands = new(StringComparer.OrdinalIgnoreCase)
        { "TYPE", "MODE", "STRU", "OPTS", "FEAT", "SYST", "PASV", "EPSV", "PBSZ", "PROT", "AUTH", "NOOP", "QUIT", "REST", "ABOR", "CCC", "HOST", "CLNT" };

    /// <summary>Nettoyage d'une ligne de FluentFTP (une instance par connexion : retient le dernier argument envoyé).</summary>
    public sealed class FtpFilter
    {
        private string? _lastArgument;

        public string? Clean(string message)
        {
            var text = message.Trim();
            if (text.Length == 0) return null;
            if (text.StartsWith("Command:", StringComparison.OrdinalIgnoreCase)) return CleanCommand(text["Command:".Length..].Trim());
            if (text.StartsWith("Response:", StringComparison.OrdinalIgnoreCase)) return CleanResponse(text["Response:".Length..].Trim());
            if (text.StartsWith("Status:", StringComparison.OrdinalIgnoreCase)) return Hide(text);
            if (text.StartsWith("Error:", StringComparison.OrdinalIgnoreCase) || text.StartsWith("Warning:", StringComparison.OrdinalIgnoreCase)) return Hide(text);
            // Le reste (détail des appels, listes de fichiers) peut contenir des noms : jamais noté.
            return null;
        }

        private string CleanCommand(string command)
        {
            var m = FtpCommand.Match(command);
            if (!m.Success) return L.T("commande envoyée");
            var verb = m.Groups["verb"].Value.ToUpperInvariant();
            if (verb is "USER" or "PASS" or "ACCT") return $"> {verb} ***";
            if (!m.Groups["arg"].Success) { _lastArgument = null; return $"> {verb}"; }
            var arg = m.Groups["arg"].Value.Trim();
            if (KeywordCommands.Contains(verb)) { _lastArgument = null; return $"> {verb} {arg}"; }
            _lastArgument = arg;
            return $"> {verb} <nom>";
        }

        private string? CleanResponse(string response)
        {
            // Message d'accueil (220) : jamais noté (choix D1), seulement son code.
            if (response.StartsWith("220", StringComparison.Ordinal)) return "< 220 " + L.T("(message d'accueil non noté)");
            // Réponse sur plusieurs lignes (liste de fonctions…) : seulement la première.
            var first = response.Split('\n')[0].Trim();
            return "< " + Hide(first);
        }

        /// <summary>Retire de la réponse le nom envoyé avec la dernière commande (« 550 photo.jpg: No such file »).</summary>
        private string Hide(string text)
        {
            if (_lastArgument is { Length: > 0 } arg)
            {
                text = text.Replace(arg, "<nom>", StringComparison.OrdinalIgnoreCase);
                var name = arg.TrimEnd('/').Split('/').Last();
                if (name.Length >= 2) text = text.Replace(name, "<nom>", StringComparison.OrdinalIgnoreCase);
            }
            return text;
        }
    }

    // ---------- WebDAV ----------

    /// <summary>Intermédiaire HTTP du client WebDAV : méthode, code de réponse et durée (jamais l'adresse).</summary>
    public sealed class WebDavHandler(HttpMessageHandler inner, string logName) : DelegatingHandler(inner)
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (!AppLog.DetailEnabled) return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
            var clock = Stopwatch.StartNew();
            try
            {
                var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
                AppLog.Detail(LogCategory.Connection, L.F("{0} : WebDAV : {1} → {2} {3} en {4} ms", logName, request.Method.Method,
                    (int)response.StatusCode, response.ReasonPhrase ?? string.Empty, clock.ElapsedMilliseconds));
                return response;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                AppLog.Detail(LogCategory.Connection, L.F("{0} : WebDAV : {1} → {2} : {3}", logName, request.Method.Method, ex.GetType().Name, ex.Message));
                throw;
            }
        }
    }
}
