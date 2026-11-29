// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using System.Security.Cryptography;
using System.Text.Json;

namespace TwinPanel.Core.Updates;

/// <summary>Façon dont TwinPanel est installé ; elle décide du fichier à télécharger. None : pas de mise à jour automatique.</summary>
public enum UpdateKind { None, Setup, Portable, Deb, Rpm, AppImage }

public sealed record UpdateFile(UpdateKind Kind, string Name, long Size, string Sha256);

/// <summary>
/// Liste signée des fichiers d'une version (twinpanel-update.json et sa signature .sig, dans la Release).
/// La version et le système sont dans la partie signée : un ancien fichier signé ne peut pas passer pour une nouvelle version.
/// </summary>
public sealed record UpdateManifest(string System, AppVersion Version, IReadOnlyList<UpdateFile> Files)
{
    public const string FileName = "twinpanel-update.json";
    public const string SignatureName = FileName + ".sig";
    private const string Product = "TwinPanel";
    private const string NameCharacters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789._-";

    public static string SystemName(bool windows) => windows ? "windows" : "linux";

    public byte[] Write() => JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object>
    {
        ["product"] = Product,
        ["system"] = System,
        ["version"] = Version.ToString(),
        ["files"] = Files.Select(f => new Dictionary<string, object>
        {
            ["kind"] = f.Kind.ToString(), ["name"] = f.Name, ["size"] = f.Size, ["sha256"] = f.Sha256,
        }).ToList(),
    }, new JsonSerializerOptions { WriteIndented = true });

    /// <summary>null : contenu inattendu.</summary>
    public static UpdateManifest? Read(byte[] json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.GetProperty("product").GetString() != Product) return null;
            if (!AppVersion.TryParse(root.GetProperty("version").GetString(), out var version)) return null;
            var files = new List<UpdateFile>();
            foreach (var f in root.GetProperty("files").EnumerateArray())
            {
                if (!Enum.TryParse<UpdateKind>(f.GetProperty("kind").GetString(), out var kind)) continue; // sorte inconnue de cette version
                var name = f.GetProperty("name").GetString() ?? string.Empty;
                var sha = f.GetProperty("sha256").GetString() ?? string.Empty;
                // Un nom simple, jamais un chemin.
                if (name.Length == 0 || name[0] is '.' or '-' || name.Any(c => !NameCharacters.Contains(c))) return null;
                if (sha.Length != 64 || !sha.All(char.IsAsciiHexDigit)) return null;
                files.Add(new UpdateFile(kind, name, f.GetProperty("size").GetInt64(), sha.ToLowerInvariant()));
            }
            return new UpdateManifest(root.GetProperty("system").GetString() ?? string.Empty, version, files);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { return null; }
    }
}

/// <summary>Signature des mises à jour : ECDSA P-256 et SHA-256. La clé privée reste chez l'auteur, la clé publique est dans TwinPanel.</summary>
public static class UpdateSignature
{
    private const string Resource = "TwinPanel.Core.Updates.update-public-key.pem";

    /// <summary>Clés publiques livrées avec TwinPanel (plusieurs possibles, pour changer de clé un jour) ; vide : mises à jour désactivées.</summary>
    public static string PublicKeys { get; } = LoadPublicKeys();

    private static string LoadPublicKeys()
    {
        using var stream = typeof(UpdateSignature).Assembly.GetManifestResourceStream(Resource);
        if (stream is null) return string.Empty;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public static string Sign(byte[] data, ECDsa key) => Convert.ToBase64String(key.SignData(data, HashAlgorithmName.SHA256));

    public static bool Verify(byte[] data, string signature, string publicKeys)
    {
        byte[] sig;
        try { sig = Convert.FromBase64String(signature.Trim()); }
        catch (FormatException) { return false; }
        var rest = publicKeys.AsSpan();
        while (PemEncoding.TryFind(rest, out var f))
        {
            using var key = ECDsa.Create();
            try
            {
                key.ImportFromPem(rest[f.Location]);
                if (key.VerifyData(data, sig, HashAlgorithmName.SHA256)) return true;
            }
            catch (Exception ex) when (ex is CryptographicException or ArgumentException) { }
            rest = rest[f.Location.End..];
        }
        return false;
    }
}
