// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using TwinPanel.Core.Remote;

namespace TwinPanel.Core.Tests;

/// <summary>Fenêtre de choix d'un dossier sur un serveur (bouton « … »).</summary>
public class RemoteFolderPickTests
{
    [Fact]
    public void Start_tries_the_typed_folder_then_its_parents()
    {
        Assert.Equal(["/home/utilisateur/neuf", "/home/utilisateur", "/home", "/"],
            RemoteFolderPick.StartCandidates("/home/utilisateur/neuf/"));
        Assert.Equal(["/"], RemoteFolderPick.StartCandidates("/"));
        Assert.Equal(["/"], RemoteFolderPick.StartCandidates(""));
    }

    [Fact]
    public void Segments_start_with_the_server_then_each_folder()
    {
        var s = RemoteFolderPick.Segments("serveur", "/var/www/site");
        Assert.Equal(["serveur", "var", "www", "site"], s.Select(x => x.Label));
        Assert.Equal(["/", "/var", "/var/www", "/var/www/site"], s.Select(x => x.Path));
        Assert.Single(RemoteFolderPick.Segments("serveur", "/"));
    }

    [Fact]
    public void Folders_are_sorted_without_unsafe_names_or_duplicates()
    {
        var f = RemoteFolderPick.Folders(["photos", "..", ".", "Archives", "a/b", "photos", "bureau"]);
        Assert.Equal(["Archives", "bureau", "photos"], f);
    }

    [Fact]
    public void New_folder_name_is_checked()
    {
        string[] existing = ["photos"];
        Assert.Null(RemoteFolderPick.CheckNewName("  sauvegardes ", existing));
        Assert.NotNull(RemoteFolderPick.CheckNewName("", existing));
        Assert.NotNull(RemoteFolderPick.CheckNewName("..", existing));
        Assert.NotNull(RemoteFolderPick.CheckNewName("a/b", existing));
        Assert.NotNull(RemoteFolderPick.CheckNewName("a\\b", existing));
        Assert.NotNull(RemoteFolderPick.CheckNewName("photos", existing));
        Assert.Null(RemoteFolderPick.CheckNewName("Photos", existing)); // Linux distingue les majuscules
    }
}
