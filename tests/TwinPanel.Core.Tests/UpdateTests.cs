// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using TwinPanel.Core.Updates;

namespace TwinPanel.Core.Tests;

public class UpdateTests
{
    private const string Page = "https://github.com/georgeschris01/TwinPanel/releases/";
    private static readonly ECDsa Key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private static readonly string Public = Key.ExportSubjectPublicKeyInfoPem();

    private static AppVersion V(string s) => AppVersion.TryParse(s, out var v) ? v : throw new FormatException(s);

    private static string Release(string tag, bool pre, bool draft = false, bool signed = true, string? file = null) =>
        $$"""{"tag_name":"{{tag}}","draft":{{(draft ? "true" : "false")}},"prerelease":{{(pre ? "true" : "false")}},"html_url":"{{Page}}tag/{{tag}}","assets":[{{string.Join(",",
            new[] { signed ? UpdateManifest.FileName : null, signed ? UpdateManifest.SignatureName : null, file }.OfType<string>()
                .Select(n => $$"""{"name":"{{n}}","browser_download_url":"{{Page}}download/{{tag}}/{{n}}"}"""))}}]}""";

    [Theory]
    [InlineData("0.8.9", "0.8.12")]
    [InlineData("0.1.14-beta", "0.1.14")]
    [InlineData("0.1.14", "0.1.15-beta")]
    [InlineData("0.8.12", "1.0.0")]
    public void Ordre_des_versions(string older, string newer)
    {
        Assert.True(V(older).CompareTo(V(newer)) < 0);
        Assert.True(V(newer).CompareTo(V(older)) > 0);
        Assert.Equal(newer, V(newer + "+abc").ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1.2")]
    [InlineData("1.2.3.4")]
    [InlineData(" 1.2.3")]
    [InlineData("1.-2.3")]
    public void Version_refusée(string? text) => Assert.False(AppVersion.TryParse(text, out _));

    [Theory]
    [InlineData(UpdateChannel.Stable, "0.8.12", null)] // préversion installée : jamais de retour à la stable plus ancienne
    [InlineData(UpdateChannel.Stable, "0.8.8", "0.8.9")]
    [InlineData(UpdateChannel.Preview, "0.8.9", "0.8.12")]
    [InlineData(UpdateChannel.Preview, "0.8.12", null)]
    public void Version_choisie_selon_le_canal(UpdateChannel channel, string current, string? expected)
    {
        var json = "[" + string.Join(",", Release("v0.8.13", false, draft: true), Release("v0.8.14", false, signed: false), Release("linux-v0.9.0", false),
            Release("v0.8.12", true), Release("v0.8.11", true), Release("v0.8.9", false)) + "]";
        Assert.Equal(expected, UpdateFeed.Choose(UpdateFeed.ParseReleases(json, windows: true), channel, V(current))?.Version.ToString());
        Assert.Equal("0.9.0", UpdateFeed.Choose(UpdateFeed.ParseReleases(json, windows: false), channel, V("0.1.16"))?.Version.ToString());
    }

    [Fact]
    public void Adresse_hors_du_dépôt_ignorée()
    {
        var r = UpdateFeed.ParseReleases("[" + Release("v1.0.0", false).Replace("https://github.com/georgeschris01/TwinPanel/", "https://exemple.org/") + "]", true);
        Assert.Empty(r.Single().Assets);
        Assert.Throws<UpdateException>(() => UpdateFeed.ParseReleases("<html>", true));
        Assert.Throws<UpdateException>(() => UpdateFeed.ParseReleases("{}", true));
    }

    [Fact]
    public void Signature_et_changement_de_clé()
    {
        var data = Encoding.UTF8.GetBytes("bonjour");
        var sig = UpdateSignature.Sign(data, Key);
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var otherPublic = other.ExportSubjectPublicKeyInfoPem();
        Assert.True(UpdateSignature.Verify(data, sig + "\n", Public));
        Assert.True(UpdateSignature.Verify(data, sig, otherPublic + "\n" + Public));
        Assert.False(UpdateSignature.Verify(data, sig, otherPublic));
        Assert.False(UpdateSignature.Verify(Encoding.UTF8.GetBytes("bonsoir"), sig, Public));
        Assert.False(UpdateSignature.Verify(data, "pas du base64 !", Public));
        Assert.False(UpdateSignature.Verify(data, sig, string.Empty));
    }

    [Theory]
    [InlineData("../x.exe")]
    [InlineData("a/b.exe")]
    [InlineData("..")]
    [InlineData("-o.deb")]
    [InlineData("C:x.exe")]
    [InlineData("")]
    public void Nom_de_fichier_dangereux_refusé(string name) =>
        Assert.Null(UpdateManifest.Read(new UpdateManifest("windows", V("1.0.0"), [new(UpdateKind.Setup, name, 1, new string('a', 64))]).Write()));

    private sealed class Fake(Dictionary<string, byte[]> files) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(files.TryGetValue(request.RequestUri!.Segments[^1], out var b)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(b) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    private static readonly byte[] Setup = Encoding.UTF8.GetBytes("programme d'installation");

    private static (UpdateFeed Feed, UpdateRelease Release) Published(string signedVersion = "1.0.0", string system = "windows", byte[]? served = null, ECDsa? key = null)
    {
        var manifest = new UpdateManifest(system, V(signedVersion), [new(UpdateKind.Setup, "s.exe", Setup.Length, Convert.ToHexStringLower(SHA256.HashData(Setup)))]).Write();
        var feed = new UpdateFeed(new Fake(new()
        {
            [UpdateManifest.FileName] = manifest,
            [UpdateManifest.SignatureName] = Encoding.UTF8.GetBytes(UpdateSignature.Sign(manifest, key ?? Key)),
            ["s.exe"] = served ?? Setup,
            ["releases"] = Encoding.UTF8.GetBytes("[" + Release("v1.0.0", false, file: "s.exe") + "]"),
        }), Public);
        return (feed, UpdateFeed.ParseReleases("[" + Release("v1.0.0", false, file: "s.exe") + "]", true).Single());
    }

    [Fact]
    public async Task Recherche_téléchargement_et_contrôle()
    {
        using var dir = new TempDir();
        var (feed, _) = Published();
        using (feed)
        {
            var release = await feed.FindAsync(true, UpdateChannel.Stable, V("0.9.0"), default);
            var file = await feed.GetFileAsync(release!, true, UpdateKind.Setup, default);
            var path = Path.Combine(dir.Path, file.Name);
            await feed.DownloadAsync(release!, file, path, null, default);
            Assert.Equal(Setup, File.ReadAllBytes(path));
            UpdateFeed.OpenVerified(path, file).Dispose();
            File.WriteAllText(path, "changé entre-temps");
            Assert.Throws<UpdateException>(() => UpdateFeed.OpenVerified(path, file));
            await Assert.ThrowsAsync<UpdateException>(() => feed.GetFileAsync(release!, true, UpdateKind.Portable, default));
        }
    }

    [Fact]
    public async Task Ancienne_liste_signée_autre_système_ou_autre_clé_refusés()
    {
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        foreach (var (feed, release) in new[] { Published(signedVersion: "0.9.0"), Published(system: "linux"), Published(key: other) })
            using (feed)
                await Assert.ThrowsAsync<UpdateException>(() => feed.GetFileAsync(release, true, UpdateKind.Setup, default));
    }

    [Theory]
    [InlineData("programme d'installatioN")]
    [InlineData("programme")]
    [InlineData("programme d'installation avec autre chose")]
    public async Task Fichier_différent_refusé_et_effacé(string served)
    {
        using var dir = new TempDir();
        var (feed, release) = Published(served: Encoding.UTF8.GetBytes(served));
        using (feed)
        {
            var file = await feed.GetFileAsync(release, true, UpdateKind.Setup, default);
            var path = Path.Combine(dir.Path, "s.exe");
            await Assert.ThrowsAsync<UpdateException>(() => feed.DownloadAsync(release, file, path, null, default));
            Assert.False(File.Exists(path));
        }
    }

    [Fact]
    public async Task Téléchargement_annulé_effacé()
    {
        using var dir = new TempDir();
        var (feed, release) = Published();
        using (feed)
        {
            var file = await feed.GetFileAsync(release, true, UpdateKind.Setup, default);
            var path = Path.Combine(dir.Path, "s.exe");
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => feed.DownloadAsync(release, file, path, null, new CancellationToken(true)));
            Assert.False(File.Exists(path));
        }
    }

    private static void Put(string root, string relative, string text)
    {
        var f = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(f)!);
        File.WriteAllText(f, text);
    }

    private static string Old(TempDir dir)
    {
        var target = Path.Combine(dir.Path, "TwinPanel");
        Put(target, "TwinPanel.exe", "ancien");
        Put(target, "portable.txt", "à moi");
        Put(target, "Data/settings.json", "mes réglages");
        Put(target, "lib/a.dll", "ancien");
        Put(target, "lib/abandon.dll", "ancien");
        Put(target, "Documents/mes notes.txt", "à moi");
        return target;
    }

    private static MemoryStream Zip(params string[] names)
    {
        var m = new MemoryStream();
        using (var z = new ZipArchive(m, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var n in names)
                using (var w = new StreamWriter(z.CreateEntry(n).Open())) w.Write("nouveau");
        m.Position = 0;
        return m;
    }

    [Fact]
    public void Portable_remplacé_sans_toucher_aux_données()
    {
        using var dir = new TempDir();
        var target = Old(dir);
        var stage = Path.Combine(target, PortableSwap.StageName);
        PortableSwap.Extract(Zip("TwinPanel/TwinPanel.exe", "TwinPanel/lib/a.dll", "TwinPanel/lib/b.dll", "TwinPanel/Documents/README.md",
            "TwinPanel/portable.txt", "TwinPanel/Data/settings.json", "autre/x.txt"), stage);
        PortableSwap.Apply(stage, target);
        string Read(string r) => File.ReadAllText(Path.Combine(target, r));
        Assert.Equal("nouveau", Read("TwinPanel.exe"));
        Assert.Equal("nouveau", Read("lib/a.dll"));
        Assert.Equal("nouveau", Read("lib/b.dll"));
        Assert.Equal("mes réglages", Read("Data/settings.json"));
        Assert.Equal("à moi", Read("portable.txt"));
        Assert.Equal("à moi", Read("Documents/mes notes.txt"));
        Assert.False(File.Exists(Path.Combine(target, "lib/abandon.dll")));
        PortableSwap.CleanUp(target);
        Assert.Empty(Directory.EnumerateFiles(target, "*" + PortableSwap.OldSuffix, SearchOption.AllDirectories));
        Assert.False(Directory.Exists(stage));
    }

    [Fact]
    public void Portable_remis_en_place_après_un_échec()
    {
        using var dir = new TempDir();
        var target = Old(dir);
        var stage = Path.Combine(dir.Path, "stage");
        PortableSwap.Extract(Zip("TwinPanel/TwinPanel.exe", "TwinPanel/lib/a.dll", "TwinPanel/lib/z.dll"), stage);
        Directory.CreateDirectory(Path.Combine(target, "lib", "z.dll")); // un dossier à la place d'un fichier : la copie échoue
        Assert.ThrowsAny<Exception>(() => PortableSwap.Apply(stage, target));
        foreach (var f in new[] { "TwinPanel.exe", "lib/a.dll", "lib/abandon.dll" }) Assert.Equal("ancien", File.ReadAllText(Path.Combine(target, f)));
    }

    [Fact]
    public void Portable_zip_piégé_ou_incomplet()
    {
        using var dir = new TempDir();
        Assert.Throws<InvalidDataException>(() => PortableSwap.Extract(Zip("TwinPanel/TwinPanel.exe", "TwinPanel/lib/../../../piege.txt"), Path.Combine(dir.Path, "a", "b")));
        Assert.False(File.Exists(Path.Combine(dir.Path, "piege.txt")));
        Assert.Throws<InvalidDataException>(() => PortableSwap.Extract(Zip("TwinPanel/lib/a.dll"), Path.Combine(dir.Path, "c")));
    }

    [Fact]
    public void Façon_dont_TwinPanel_est_installé()
    {
        Func<string, bool> Has(params string[] f) => f.Contains;
        Assert.Equal(UpdateKind.Setup, UpdateTarget.Detect(true, @"C:\x\", false, false, true, null, Has()));
        Assert.Equal(UpdateKind.None, UpdateTarget.Detect(true, @"C:\x\", false, false, false, null, Has()));
        Assert.Equal(UpdateKind.Portable, UpdateTarget.Detect(true, @"E:\x\", true, false, false, null, Has()));
        Assert.Equal(UpdateKind.None, UpdateTarget.Detect(true, @"E:\x\", true, true, false, null, Has()));
        const string Lib = "/usr/lib/twinpanel/", Dpkg = "/var/lib/dpkg/info/twinpanel.list", Pk = "/usr/bin/pkexec";
        Assert.Equal(UpdateKind.Deb, UpdateTarget.Detect(false, Lib, false, false, false, null, Has(Pk, Dpkg, "/usr/bin/apt-get")));
        Assert.Equal(UpdateKind.Rpm, UpdateTarget.Detect(false, Lib, false, false, false, null, Has(Pk, "/usr/bin/dnf")));
        Assert.Equal(UpdateKind.None, UpdateTarget.Detect(false, Lib, false, false, false, null, Has(Dpkg, "/usr/bin/apt-get")));
        Assert.Equal(UpdateKind.None, UpdateTarget.Detect(false, "/home/moi/dev/", false, false, false, null, Has(Pk, Dpkg)));
        Assert.Equal(UpdateKind.AppImage, UpdateTarget.Detect(false, "/tmp/.mount/usr/lib/twinpanel/", false, false, false, "/home/moi/T.AppImage", Has("/home/moi/T.AppImage")));
    }

    [Fact]
    public void Réglages_et_fréquence()
    {
        using var dir = new TempDir();
        Assert.Null(UpdateSettings.Load(dir.Path).AutoCheck);
        var now = new DateTime(2026, 11, 29, 10, 0, 0, DateTimeKind.Utc);
        new UpdateSettings { AutoCheck = true, Channel = UpdateChannel.Preview, LastCheckUtc = now, Skipped = "1.0.0" }.Save(dir.Path);
        var s = UpdateSettings.Load(dir.Path);
        Assert.True(s is { AutoCheck: true, Channel: UpdateChannel.Preview, Skipped: "1.0.0" });
        Assert.False(s.IsDue(now.AddHours(23)));
        Assert.True(s.IsDue(now.AddHours(24)));
        Assert.True(s.IsDue(now.AddDays(-3))); // horloge reculée
        File.WriteAllText(UpdateSettings.PathIn(dir.Path), "abîmé");
        Assert.Null(UpdateSettings.Load(dir.Path).AutoCheck);
    }

    /// <summary>Le script de l'administrateur, lancé sans pkexec et avec de faux apt-get et dnf : empreinte, sorte de paquet, rien laissé derrière.</summary>
    [Theory]
    [InlineData(UpdateKind.Deb, true, "apt")]
    [InlineData(UpdateKind.Rpm, true, "dnf")]
    [InlineData(UpdateKind.Deb, false, null)]
    public void Script_d_installation_Linux(UpdateKind kind, bool rightHash, string? expected)
    {
        if (!OperatingSystem.IsLinux()) return;
        using var dir = new TempDir();
        var package = Path.Combine(dir.Path, "paquet avec espace");
        File.WriteAllText(package, "paquet");
        foreach (var (name, word) in new[] { ("apt-get", "apt"), ("dnf", "dnf") })
        {
            var f = Path.Combine(dir.Path, name);
            File.WriteAllText(f, $"#!/bin/sh\nfor a; do last=$a; done\ncat \"$last\" > /dev/null && echo {word} > '{dir.Path}/appel'\necho \"$last\" > '{dir.Path}/fichier'\n");
            File.SetUnixFileMode(f, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        var sha = rightHash ? Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(package))) : new string('0', 64);
        var info = LinuxPackageInstall.StartInfo(package, sha, kind);
        Assert.Equal("pkexec", info.FileName);
        info.FileName = info.ArgumentList[0];
        info.ArgumentList.RemoveAt(0);
        info.Environment["PATH"] = dir.Path + ":" + Environment.GetEnvironmentVariable("PATH");
        using var p = Process.Start(info)!;
        p.WaitForExit();
        Assert.Equal(rightHash ? 0 : 90, p.ExitCode);
        var call = Path.Combine(dir.Path, "appel");
        Assert.Equal(expected, File.Exists(call) ? File.ReadAllText(call).Trim() : null);
        if (rightHash) Assert.False(File.Exists(File.ReadAllText(Path.Combine(dir.Path, "fichier")).Trim()));
    }
}
