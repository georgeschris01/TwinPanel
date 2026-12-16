// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using TwinPanel.Core.Navigation;
using TwinPanel.Core.Remote;

namespace TwinPanel.Core.Tests;

/// <summary>Capacité des disques (PC, SFTP, SCP, WebDAV) et complétion des chemins par Tab.</summary>
public class DiskUsageTests
{
    private const long Gio = 1024L * 1024 * 1024;

    [Fact]
    public void Usage_computes_used_part_and_almost_full()
    {
        var u = new DiskUsage(100 * Gio, 25 * Gio, "C:");
        Assert.Equal(75 * Gio, u.Used);
        Assert.Equal(75, u.UsedPercent);
        Assert.False(u.IsAlmostFull);
        Assert.True(new DiskUsage(100 * Gio, 5 * Gio).IsAlmostFull);
        Assert.StartsWith("C:", u.Text, StringComparison.Ordinal);
        Assert.Contains("75 %", u.Details, StringComparison.Ordinal);
    }

    [Fact]
    public void Incoherent_values_give_nothing()
    {
        Assert.Null(DiskUsage.Valid(0, 0));
        Assert.Null(DiskUsage.Valid(10, 20));
        Assert.Null(DiskUsage.Valid(10, -1));
        Assert.NotNull(DiskUsage.Valid(10, 10));
    }

    [Fact]
    public void Statvfs_blocks_are_converted()
    {
        var u = DiskUsage.FromBlocks(4096, 1000, 250);
        Assert.NotNull(u);
        Assert.Equal(4096L * 1000, u.Total);
        Assert.Equal(4096L * 250, u.Free);
        Assert.Null(DiskUsage.FromBlocks(0, 1000, 250));
        Assert.Null(DiskUsage.FromBlocks(4096, 0, 0));
        Assert.Null(DiskUsage.FromBlocks(ulong.MaxValue, 2, 1));
    }

    [Fact]
    public void Df_output_is_read_even_with_spaces_in_names()
    {
        const string gnu = "Filesystem     1024-blocks     Used Available Capacity Mounted on\n/dev/sda1        102400000 76800000  25600000      75% /\n";
        var u = DiskUsage.ParseDf(gnu);
        Assert.NotNull(u);
        Assert.Equal(102400000L * 1024, u.Total);
        Assert.Equal(25600000L * 1024, u.Free);

        const string spaces = "Sys. de fichiers blocs de 1024 Utilisé Disponible Capacité Monté sur\n//nas/Mes Films 2000 500 1500 25% /mnt/Mes Films\n";
        var s = DiskUsage.ParseDf(spaces);
        Assert.NotNull(s);
        Assert.Equal(2000L * 1024, s.Total);
        Assert.Equal(1500L * 1024, s.Free);

        Assert.Null(DiskUsage.ParseDf(null));
        Assert.Null(DiskUsage.ParseDf("df: /x: No such file or directory"));
        Assert.Equal("df -Pk '/home/a b' 2>/dev/null", DiskUsage.DfCommand(ScpFileSystem.Quote("/home/a b")));
    }

    [Fact]
    public void WebDav_quota_is_read()
    {
        const string xml = """
            <?xml version="1.0"?>
            <d:multistatus xmlns:d="DAV:"><d:response><d:href>/dav/</d:href><d:propstat><d:prop>
            <d:quota-available-bytes>3000</d:quota-available-bytes><d:quota-used-bytes>1000</d:quota-used-bytes>
            </d:prop><d:status>HTTP/1.1 200 OK</d:status></d:propstat></d:response></d:multistatus>
            """;
        var u = WebDavFileSystem.ParseQuota(xml);
        Assert.NotNull(u);
        Assert.Equal(4000, u.Total);
        Assert.Equal(3000, u.Free);
        // Nextcloud sans limite : valeur négative ; quota absent : inconnu.
        Assert.Null(DiskUsage.FromQuota("-3", "1000"));
        Assert.Null(DiskUsage.FromQuota(null, "1000"));
        Assert.Null(WebDavFileSystem.ParseQuota("<d:multistatus xmlns:d=\"DAV:\" />"));
    }

    [Fact]
    public void Local_disk_of_the_temp_folder_is_known()
    {
        var u = DiskUsage.ForLocalPath(Path.GetTempPath());
        Assert.NotNull(u);
        Assert.True(u.Total > 0 && u.Free <= u.Total);
        Assert.Null(DiskUsage.ForLocalPath(string.Empty));
    }

    // ---- Complétion par Tab ----

    private static Func<string, CancellationToken, Task<IReadOnlyList<string>>> Folders(Dictionary<string, string[]> tree) =>
        (folder, _) => Task.FromResult<IReadOnlyList<string>>(tree.TryGetValue(folder, out var names) ? names : []);

    [Fact]
    public void Split_separates_folder_and_typed_name()
    {
        Assert.Equal((@"D:\", "pro", '\\'), PathCompletion.Split(@"D:\pro"));
        Assert.Equal(("sftp://nas/home/", "ut", '/'), PathCompletion.Split("sftp://nas/home/ut"));
        Assert.Null(PathCompletion.Split("nom"));
    }

    [Fact]
    public async Task Single_match_completes_then_goes_inside()
    {
        var list = Folders(new() { [@"D:\"] = ["projets", "Photos"], [@"D:\projets\"] = ["TwinPanel"] });
        var c = new PathCompletion();
        Assert.Equal(@"D:\projets\", await c.NextAsync(@"D:\pro", false, list));
        Assert.Equal(@"D:\projets\TwinPanel\", await c.NextAsync(@"D:\projets\", false, list));
        // Plus rien dessous : Tab garde son rôle habituel.
        Assert.Null(await c.NextAsync(@"D:\projets\TwinPanel\", false, list));
    }

    [Fact]
    public async Task Several_matches_cycle_forward_and_back()
    {
        var list = Folders(new() { ["/home/"] = ["docs", "dev", "Bureau"] });
        var c = new PathCompletion();
        var first = await c.NextAsync("/home/d", false, list);
        Assert.Equal("/home/dev/", first);
        var second = await c.NextAsync(first!, false, list);
        Assert.Equal("/home/docs/", second);
        Assert.Equal("/home/dev/", await c.NextAsync(second!, false, list));
        Assert.Equal("/home/docs/", await c.NextAsync("/home/dev/", true, list));
        // On a tapé autre chose : nouvelle complétion.
        Assert.Equal("/home/Bureau/", await c.NextAsync("/home/B", false, list));
    }

    [Fact]
    public async Task Nothing_to_complete_gives_null()
    {
        var list = Folders(new() { [@"C:\"] = ["Windows"] });
        var c = new PathCompletion();
        Assert.Null(await c.NextAsync(@"C:\zz", false, list));
        Assert.Null(await c.NextAsync("sans-separateur", false, list));
        Assert.Null(await c.NextAsync(@"C:\W", true, list)); // Maj+Tab hors d'un tour : case précédente
        Assert.Null(await c.NextAsync(@"C:\W", false, (_, _) => throw new UnauthorizedAccessException()));
    }

    [Fact]
    public void Matching_ignores_dots_and_sorts()
    {
        var names = PathCompletion.Matching(["b", ".", "..", "a", "a"], string.Empty);
        Assert.Equal(new[] { "a", "b" }, names);
    }

    [Fact]
    public void Local_folders_are_listed()
    {
        using var t = new TempDir();
        t.Dir("alpha");
        t.Dir("beta");
        t.File("fichier.txt");
        var names = PathCompletion.LocalFolders(t.Path + Path.DirectorySeparatorChar);
        Assert.Equal(new[] { "alpha", "beta" }, names.Order());
        Assert.Empty(PathCompletion.LocalFolders(Path.Combine(t.Path, "absent")));
        Assert.Empty(PathCompletion.LocalFolders("relatif"));
    }
}
