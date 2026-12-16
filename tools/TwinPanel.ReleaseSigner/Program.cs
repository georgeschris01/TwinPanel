// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
// Outil de l'auteur (jamais livré) : crée la clé de signature des mises à jour et signe les fichiers d'une version.
// La phrase secrète est tapée par l'auteur, jamais affichée ni enregistrée. La clé privée, chiffrée, reste hors du projet.
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using TwinPanel.Core.Updates;

Console.OutputEncoding = Encoding.UTF8;
var keyFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "TwinPanel-cle", "twinpanel-cle-privee.pem");
var root = Path.GetFullPath(args.Length > 1 ? args[1] : ".");
var publicFile = Path.Combine(root, "src", "TwinPanel.Core", "Updates", "update-public-key.pem");
try
{
    return args.FirstOrDefault() switch { "cle" => CreateKey(), "signer" => SignAll(), _ => Fail("Utilisation : creer-cle.bat ou signer-version.bat") };
}
catch (CryptographicException) { return Fail("Phrase secrète fausse, ou clé abîmée."); }

int CreateKey()
{
    if (File.Exists(keyFile)) return Fail($"Une clé existe déjà : {keyFile}\nElle n'est pas remplacée : les versions installées ne reconnaîtraient pas la nouvelle.");
    if (File.Exists(publicFile)) return Fail($"Le projet a déjà une clé publique : {publicFile}");
    Console.WriteLine("Choisis une phrase secrète longue (16 caractères au moins). Rien ne s'affiche pendant que tu tapes.");
    var phrase = ReadSecret("Phrase secrète : ");
    if (phrase.Length < 16) return Fail("Trop courte : 16 caractères au moins.");
    if (phrase != ReadSecret("Encore une fois : ")) return Fail("Les deux phrases sont différentes.");
    using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    var pem = key.ExportEncryptedPkcs8PrivateKeyPem(phrase, new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 600_000));
    Directory.CreateDirectory(Path.GetDirectoryName(keyFile)!);
    File.WriteAllText(keyFile, pem + "\n");
    File.WriteAllText(publicFile, key.ExportSubjectPublicKeyInfoPem() + "\n");
    Console.WriteLine($"\nClé privée (chiffrée) : {keyFile}\n  -> fais-en une copie sur une clé USB, par exemple.\nClé publique : {publicFile}\n  -> elle sera dans TwinPanel, elle n'est pas secrète.");
    return 0;
}

int SignAll()
{
    if (!File.Exists(keyFile) || !File.Exists(publicFile)) return Fail("Pas de clé : lance d'abord creer-cle.bat.");
    var props = XDocument.Load(Path.Combine(root, "Directory.Build.props")).Descendants().ToList();
    var windows = props.First(e => e.Name.LocalName == "Version" && e.Attribute("Condition") is null).Value;
    var linux = props.First(e => e.Name.LocalName == "LinuxVersion").Value;
    var output = Path.Combine(root, "installer-output");
    var sets = new[]
    {
        Build("windows", windows, Path.Combine(output, "windows"),
            (UpdateKind.Setup, Path.Combine(output, "windows", $"TwinPanel-Setup-{windows}.exe")),
            (UpdateKind.Portable, Path.Combine(output, "windows", $"TwinPanel-Portable-{windows}.zip"))),
        Build("linux", linux, Path.Combine(output, "debian-ubuntu"),
            (UpdateKind.Deb, Path.Combine(output, "debian-ubuntu", $"twinpanel_{linux}_amd64.deb")),
            (UpdateKind.AppImage, Path.Combine(output, "debian-ubuntu", $"TwinPanel-{linux}-x86_64.AppImage")),
            (UpdateKind.Rpm, Path.Combine(output, "fedora", $"twinpanel-{linux}.x86_64.rpm"))),
    }.OfType<(UpdateManifest Manifest, string Folder)>().ToList();
    if (sets.Count == 0) return Fail("Aucun fichier à signer pour les numéros de version actuels.");

    using var key = ECDsa.Create();
    key.ImportFromEncryptedPem(File.ReadAllText(keyFile), ReadSecret("Phrase secrète : "));
    foreach (var (manifest, folder) in sets)
    {
        var data = manifest.Write();
        var signature = UpdateSignature.Sign(data, key);
        if (!UpdateSignature.Verify(data, signature, File.ReadAllText(publicFile))) return Fail("Cette clé n'est pas celle du projet (clé publique différente).");
        File.WriteAllBytes(Path.Combine(folder, UpdateManifest.FileName), data);
        File.WriteAllText(Path.Combine(folder, UpdateManifest.SignatureName), signature + "\n");
        Console.WriteLine($"Signé : {manifest.System} {manifest.Version} ({string.Join(", ", manifest.Files.Select(f => f.Name))})");
    }
    return 0;
}

static (UpdateManifest, string)? Build(string system, string version, string folder, params (UpdateKind Kind, string Path)[] files)
{
    var missing = files.Where(f => !File.Exists(f.Path)).Select(f => Path.GetFileName(f.Path)).ToList();
    if (missing.Count > 0)
    {
        Console.WriteLine($"{system} {version} : pas signé, il manque {string.Join(", ", missing)}");
        return null;
    }
    if (!AppVersion.TryParse(version, out var v)) throw new FormatException(version);
    return (new UpdateManifest(system, v, files.Select(f =>
    {
        using var s = File.OpenRead(f.Path);
        return new UpdateFile(f.Kind, Path.GetFileName(f.Path), s.Length, Convert.ToHexStringLower(SHA256.HashData(s)));
    }).ToList()), folder);
}

static string ReadSecret(string label)
{
    Console.Write(label);
    var text = new StringBuilder();
    while (true)
    {
        var k = Console.ReadKey(intercept: true);
        if (k.Key == ConsoleKey.Enter) break;
        if (k.Key == ConsoleKey.Backspace) { if (text.Length > 0) text.Length--; }
        else if (!char.IsControl(k.KeyChar)) text.Append(k.KeyChar);
    }
    Console.WriteLine();
    return text.ToString();
}

static int Fail(string message)
{
    Console.WriteLine(message);
    return 1;
}
