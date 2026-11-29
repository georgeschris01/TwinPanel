// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TwinPanel.Core.About;

namespace TwinPanel.Core.Updates;

/// <summary>Une version publiée pour ce système, avec l'adresse de ses fichiers.</summary>
public sealed record UpdateRelease(AppVersion Version, bool Prerelease, string PageUrl, IReadOnlyDictionary<string, string> Assets);

/// <summary>Le fichier reçu n'est pas celui que l'auteur a publié, ou la réponse est inattendue.</summary>
public sealed class UpdateException(string message) : Exception(message);

/// <summary>
/// Mises à jour lues sur les pages publiques des Releases GitHub, sans compte. Rien n'est envoyé à part le nom « TwinPanel ».
/// Tout passe par HTTPS ; la liste des fichiers doit être signée par l'auteur et chaque fichier avoir l'empreinte de cette liste.
/// </summary>
public sealed class UpdateFeed(HttpMessageHandler? handler = null, string? publicKeys = null) : IDisposable
{
    private const string LinuxTag = "linux-v", WindowsTag = "v";
    private const int MaxSmallFile = 256 * 1024, MaxList = 8 * 1024 * 1024;
    private static readonly TimeSpan SmallTimeout = TimeSpan.FromSeconds(20), IdleTimeout = TimeSpan.FromSeconds(60);

    private readonly string _keys = publicKeys ?? UpdateSignature.PublicKeys;
    private readonly HttpClient _http = CreateClient(handler);

    private static HttpClient CreateClient(HttpMessageHandler? handler)
    {
        // Les redirections de GitHub restent en HTTPS : .NET refuse de passer de https à http.
        var http = new HttpClient(handler ?? new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(10) }) { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("TwinPanel"); // GitHub demande un nom de programme
        return http;
    }

    public void Dispose() => _http.Dispose();

    public static IReadOnlyList<UpdateRelease> ParseReleases(string json, bool windows)
    {
        var list = new List<UpdateRelease>();
        var prefix = windows ? WindowsTag : LinuxTag;
        try
        {
            using var doc = JsonDocument.Parse(json);
            foreach (var r in doc.RootElement.EnumerateArray())
            {
                var tag = r.GetProperty("tag_name").GetString() ?? string.Empty;
                if (r.GetProperty("draft").GetBoolean() || !tag.StartsWith(prefix, StringComparison.Ordinal)
                    || !AppVersion.TryParse(tag[prefix.Length..], out var version)) continue;
                var assets = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var a in r.GetProperty("assets").EnumerateArray())
                    if (a.GetProperty("name").GetString() is { } name && a.GetProperty("browser_download_url").GetString() is { } url && IsTrusted(url))
                        assets[name] = url;
                var page = r.GetProperty("html_url").GetString() ?? string.Empty;
                list.Add(new UpdateRelease(version, r.GetProperty("prerelease").GetBoolean(), IsTrusted(page) ? page : string.Empty, assets));
            }
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw Unexpected();
        }
        return list;
    }

    private static bool IsTrusted(string url) => url.StartsWith($"https://github.com/{DownloadCount.Repository}/", StringComparison.Ordinal);

    /// <summary>La plus récente version du canal, plus récente que celle installée et prévue pour la mise à jour automatique. Jamais de retour en arrière.</summary>
    public static UpdateRelease? Choose(IEnumerable<UpdateRelease> releases, UpdateChannel channel, AppVersion current) =>
        releases.Where(r => (channel == UpdateChannel.Preview || !r.Prerelease) && r.Version.CompareTo(current) > 0
                            && r.Assets.ContainsKey(UpdateManifest.FileName) && r.Assets.ContainsKey(UpdateManifest.SignatureName))
                .MaxBy(r => r.Version);

    public async Task<UpdateRelease?> FindAsync(bool windows, UpdateChannel channel, AppVersion current, CancellationToken ct) =>
        Choose(ParseReleases(Encoding.UTF8.GetString(await ReadSmallAsync(DownloadCount.ApiUri(1).ToString(), MaxList, ct).ConfigureAwait(false)), windows), channel, current);

    /// <summary>Lit la liste signée de la version et y trouve le fichier de cette sorte d'installation.</summary>
    public async Task<UpdateFile> GetFileAsync(UpdateRelease release, bool windows, UpdateKind kind, CancellationToken ct)
    {
        var json = await ReadSmallAsync(release.Assets[UpdateManifest.FileName], MaxSmallFile, ct).ConfigureAwait(false);
        var sig = await ReadSmallAsync(release.Assets[UpdateManifest.SignatureName], MaxSmallFile, ct).ConfigureAwait(false);
        if (!UpdateSignature.Verify(json, Encoding.UTF8.GetString(sig), _keys))
            throw new UpdateException(L.T("La signature de la mise à jour n'est pas celle de TwinPanel. Rien n'a été installé."));
        if (UpdateManifest.Read(json) is not { } manifest || manifest.System != UpdateManifest.SystemName(windows) || manifest.Version != release.Version
            || manifest.Files.FirstOrDefault(f => f.Kind == kind) is not { } file || !release.Assets.ContainsKey(file.Name))
            throw new UpdateException(L.T("Cette version ne contient pas de mise à jour pour cette installation de TwinPanel."));
        return file;
    }

    /// <summary>Télécharge dans target (remplacé). Taille et empreinte contrôlées ; un fichier refusé ou incomplet est effacé.</summary>
    public async Task DownloadAsync(UpdateRelease release, UpdateFile file, string target, IProgress<double>? progress, CancellationToken ct)
    {
        try
        {
            using var idle = CancellationTokenSource.CreateLinkedTokenSource(ct);
            idle.CancelAfter(IdleTimeout);
            try
            {
                using var response = await _http.GetAsync(release.Assets[file.Name], HttpCompletionOption.ResponseHeadersRead, idle.Token).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                await using var from = await response.Content.ReadAsStreamAsync(idle.Token).ConfigureAwait(false);
                await using var to = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None);
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = new byte[128 * 1024];
                long total = 0;
                int n;
                while (total <= file.Size && (n = await from.ReadAsync(buffer, idle.Token).ConfigureAwait(false)) > 0)
                {
                    idle.CancelAfter(IdleTimeout); // le délai repart à chaque morceau reçu
                    total += n;
                    hash.AppendData(buffer, 0, n);
                    await to.WriteAsync(buffer.AsMemory(0, n), ct).ConfigureAwait(false);
                    progress?.Report(Math.Min(1, (double)total / file.Size));
                }
                if (total != file.Size || Convert.ToHexStringLower(hash.GetHashAndReset()) != file.Sha256) throw WrongFile();
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw NoAnswer(); }
        }
        catch
        {
            try { File.Delete(target); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    /// <summary>
    /// Rouvre le fichier et recontrôle son empreinte ; sous Windows, personne ne peut le changer tant que le flux reste ouvert.
    /// </summary>
    public static FileStream OpenVerified(string path, UpdateFile file)
    {
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            if (Convert.ToHexStringLower(SHA256.HashData(stream)) != file.Sha256) throw WrongFile();
            stream.Position = 0;
            return stream;
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    private static UpdateException Unexpected() => new(L.T("Réponse inattendue de GitHub."));
    private static HttpRequestException NoAnswer() => new(L.T("GitHub ne répond pas."));
    internal static UpdateException WrongFile() => new(L.T("Le fichier téléchargé n'est pas celui publié (empreinte différente). Rien n'a été installé."));

    private async Task<byte[]> ReadSmallAsync(string url, int max, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(SmallTimeout);
        try
        {
            using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            // Sans compte, GitHub limite le nombre de lectures par heure et par adresse.
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
                throw new HttpRequestException(L.T("GitHub a reçu trop de demandes depuis cette connexion. Réessaie dans une heure."));
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            using var memory = new MemoryStream();
            var buffer = new byte[16 * 1024];
            int n;
            while ((n = await stream.ReadAsync(buffer, timeout.Token).ConfigureAwait(false)) > 0)
            {
                memory.Write(buffer, 0, n);
                if (memory.Length > max) throw Unexpected();
            }
            return memory.ToArray();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw NoAnswer(); }
    }
}
