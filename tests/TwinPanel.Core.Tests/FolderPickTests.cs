// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using TwinPanel.Core.Navigation;
using Xunit;

namespace TwinPanel.Core.Tests;

public class FolderPickTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "tp-folderpick-" + Guid.NewGuid().ToString("N"));

    public FolderPickTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    [Fact]
    public void Les_sous_dossiers_sont_tries_et_les_fichiers_ignores()
    {
        Directory.CreateDirectory(Path.Combine(_root, "beta"));
        Directory.CreateDirectory(Path.Combine(_root, "Alpha"));
        File.WriteAllText(Path.Combine(_root, "fichier.txt"), "x");
        var folders = FolderPick.LocalFolders(_root);
        Assert.Equal(["Alpha", "beta"], folders.Select(f => f.Name));
    }

    [Fact]
    public void Un_dossier_cache_est_signale()
    {
        var hidden = Directory.CreateDirectory(Path.Combine(_root, OperatingSystem.IsWindows() ? "cache" : ".cache"));
        if (OperatingSystem.IsWindows()) hidden.Attributes |= FileAttributes.Hidden;
        Directory.CreateDirectory(Path.Combine(_root, "visible"));
        var folders = FolderPick.LocalFolders(_root).ToDictionary(f => f.Name, f => f.Hidden);
        Assert.True(folders[hidden.Name]);
        Assert.False(folders["visible"]);
    }

    [Fact]
    public void Un_dossier_absent_donne_une_erreur()
    {
        Assert.Throws<DirectoryNotFoundException>(() => FolderPick.LocalFolders(Path.Combine(_root, "absent")));
    }

    [Fact]
    public void Une_destination_pas_encore_creee_s_ouvre_sur_son_parent()
    {
        var target = Path.Combine(_root, "nouveau", "sous-dossier");
        var candidates = FolderPick.StartCandidates(target);
        Assert.Equal(target, candidates[0]);
        Assert.Equal(Path.Combine(_root, "nouveau"), candidates[1]);
        Assert.Contains(_root, candidates);
        Assert.Equal(Path.GetPathRoot(_root), candidates[^1]);
    }

    [Fact]
    public void Les_morceaux_du_chemin_vont_de_la_racine_au_dossier()
    {
        var path = Path.Combine(_root, "a", "b");
        var segments = FolderPick.Segments(path);
        var root = Path.GetPathRoot(path)!;
        Assert.Equal(root, segments[0].Path);
        Assert.Equal(OperatingSystem.IsWindows() ? root.TrimEnd('\\') : "/", segments[0].Label);
        Assert.Equal("b", segments[^1].Label);
        Assert.Equal(path, segments[^1].Path);
        Assert.Equal(Path.Combine(_root, "a"), segments[^2].Path);
    }

    [Fact]
    public void Le_parent_s_arrete_a_la_racine()
    {
        var root = Path.GetPathRoot(_root)!;
        Assert.Null(FolderPick.Parent(root));
        Assert.Equal(root, FolderPick.Parent(Path.Combine(root, "dossier")));
        Assert.Equal(Path.Combine(root, "a"), FolderPick.Parent(Path.Combine(root, "a", "b")));
        Assert.Equal(Path.Combine(root, "a"), FolderPick.Parent(Path.Combine(root, "a", "b") + Path.DirectorySeparatorChar));
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("a/b", false)]
    [InlineData("a\\b", false)]
    [InlineData("deux:points", false)]
    [InlineData("point.", false)]
    [InlineData("..", false)]
    [InlineData("Projets 2026", true)]
    [InlineData("  Photos  ", true)]
    public void Le_nom_d_un_nouveau_dossier_est_controle(string name, bool ok)
    {
        Assert.Equal(ok, FolderPick.CheckNewName(name, []) is null);
    }

    [Fact]
    public void Un_nom_deja_pris_est_refuse()
    {
        Assert.NotNull(FolderPick.CheckNewName("Photos", ["Photos"]));
        // Sous Windows, la casse ne compte pas.
        Assert.Equal(OperatingSystem.IsWindows(), FolderPick.CheckNewName("photos", ["Photos"]) is not null);
    }

    [Fact]
    public void Les_favoris_gardent_leur_ordre_et_un_nom()
    {
        var places = FolderPick.Favorites([("Photos", "D:\\Photos"), ("", "sftp://serveur-test/home"), ("Vide", "  ")]);
        Assert.Equal(["Photos", "sftp://serveur-test/home"], places.Select(p => p.Label));
        Assert.All(places, p => Assert.Equal(FolderPick.PlaceKind.Favorite, p.Kind));
    }

    [Fact]
    public void Les_dossiers_habituels_n_existant_pas_sont_ecartes()
    {
        Assert.Empty(FolderPick.StandardFolders(_ => false));
        var all = FolderPick.StandardFolders(_ => true);
        Assert.NotEmpty(all);
        Assert.Equal(all.Count, all.Select(p => p.Path).Distinct().Count());
        if (!OperatingSystem.IsWindows()) Assert.Single(all); // Linux : seulement le dossier personnel
    }

    [Fact]
    public void Les_disques_ont_un_nom_court()
    {
        if (OperatingSystem.IsWindows())
        {
            var drives = FolderPick.Drives([("C:\\", "Système"), ("E:\\", "")]);
            Assert.Equal(["C:  Système", "E:"], drives.Select(d => d.Label));
            Assert.Equal("C:\\", drives[0].Path);
        }
        else
        {
            // Linux (choix C2) : pas de « / », le dossier personnel la remplace.
            var drives = FolderPick.Drives([("/", ""), ("/media/utilisateur/CLE", "CLE")]);
            Assert.Equal(["CLE"], drives.Select(d => d.Label));
        }
    }
}
