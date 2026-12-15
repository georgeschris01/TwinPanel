// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using TwinPanel.Core.Compare;

namespace TwinPanel.Core.Tests;

/// <summary>Synchronisation automatique : jamais de suppression, pas de recréation, conflits laissés tels quels.</summary>
public class AutoSyncTests
{
    private static readonly DateTime T0 = new(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);

    private sealed class Pair : IDisposable
    {
        public TempDir Root { get; } = new();
        public string Left => Path.Combine(Root.Path, "gauche");
        public string Right => Path.Combine(Root.Path, "droite");
        public AutoSyncStateStore States => new(Path.Combine(Root.Path, "sync-state"));
        public SyncProfile Profile { get; set; }

        public Pair(SyncDirection direction = SyncDirection.Both)
        {
            Directory.CreateDirectory(Left);
            Directory.CreateDirectory(Right);
            Profile = new SyncProfile { Name = "essai", Left = Left, Right = Right, Auto = true, Direction = direction };
        }

        public string Write(string side, string relative, string content, DateTime utc)
        {
            var path = Path.Combine(side, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
            File.SetLastWriteTimeUtc(path, utc);
            return path;
        }

        public async Task<AutoSyncResult> RunAsync()
        {
            await using var l = new LocalSyncSide(Left);
            await using var r = new LocalSyncSide(Right);
            return await AutoSyncRunner.RunAsync(Profile, l, r, States);
        }

        public void Dispose() => Root.Dispose();
    }

    [Fact]
    public async Task The_first_pass_copies_what_is_missing_on_each_side()
    {
        using var p = new Pair();
        p.Write(p.Left, "a.txt", "a", T0);
        p.Write(p.Right, Path.Combine("sous", "b.txt"), "b", T0);

        var result = await p.RunAsync();

        Assert.Equal("a", File.ReadAllText(Path.Combine(p.Right, "a.txt")));
        Assert.Equal("b", File.ReadAllText(Path.Combine(p.Left, "sous", "b.txt")));
        Assert.Empty(result.Issues);
        Assert.Empty((await p.RunAsync()).Copied); // tout est à jour
    }

    [Fact]
    public async Task A_file_deleted_on_one_side_is_neither_recreated_nor_deleted_and_is_reported_once()
    {
        using var p = new Pair();
        p.Write(p.Left, "a.txt", "a", T0);
        await p.RunAsync();
        File.Delete(Path.Combine(p.Right, "a.txt"));

        var first = await p.RunAsync();
        var second = await p.RunAsync();

        Assert.False(File.Exists(Path.Combine(p.Right, "a.txt")));
        Assert.True(File.Exists(Path.Combine(p.Left, "a.txt")));
        Assert.Equal(AutoSyncIssueKind.DeletedRight, Assert.Single(first.NewIssues).Kind);
        Assert.Single(second.Issues);
        Assert.Empty(second.NewIssues);
    }

    [Fact]
    public async Task A_deleted_folder_gives_a_single_message_and_is_not_recreated()
    {
        using var p = new Pair();
        p.Write(p.Left, Path.Combine("photos", "1.jpg"), "1", T0);
        p.Write(p.Left, Path.Combine("photos", "2.jpg"), "2", T0);
        await p.RunAsync();
        Directory.Delete(Path.Combine(p.Left, "photos"), recursive: true);

        var result = await p.RunAsync();

        Assert.False(Directory.Exists(Path.Combine(p.Left, "photos")));
        Assert.True(File.Exists(Path.Combine(p.Right, "photos", "1.jpg")));
        var issue = Assert.Single(result.Issues);
        Assert.Equal((AutoSyncIssueKind.DeletedLeft, "photos"), (issue.Kind, issue.RelativePath));
    }

    [Fact]
    public async Task A_file_changed_on_both_sides_is_left_alone()
    {
        using var p = new Pair();
        p.Write(p.Left, "a.txt", "a", T0);
        await p.RunAsync();
        p.Write(p.Left, "a.txt", "gauche", T0.AddHours(1));
        p.Write(p.Right, "a.txt", "droite!", T0.AddHours(2));

        var result = await p.RunAsync();

        Assert.Equal("gauche", File.ReadAllText(Path.Combine(p.Left, "a.txt")));
        Assert.Equal("droite!", File.ReadAllText(Path.Combine(p.Right, "a.txt")));
        Assert.Equal(AutoSyncIssueKind.Conflict, Assert.Single(result.Issues).Kind);
        Assert.Empty(result.Copied);
    }

    [Fact]
    public async Task The_memory_knows_which_side_changed_even_with_an_older_date()
    {
        using var p = new Pair();
        p.Write(p.Left, "a.txt", "a", T0);
        await p.RunAsync();
        // Version plus ancienne remise à droite (restauration) : c'est elle qui a changé, pas la gauche.
        p.Write(p.Right, "a.txt", "ancienne", T0.AddDays(-3));

        await p.RunAsync();

        Assert.Equal("ancienne", File.ReadAllText(Path.Combine(p.Left, "a.txt")));
    }

    [Fact]
    public async Task One_way_never_writes_to_the_source()
    {
        using var p = new Pair(SyncDirection.ToRight);
        p.Write(p.Left, "a.txt", "a", T0);
        p.Write(p.Right, "b.txt", "b", T0);

        await p.RunAsync();

        Assert.True(File.Exists(Path.Combine(p.Right, "a.txt")));
        Assert.False(File.Exists(Path.Combine(p.Left, "b.txt")));
    }

    [Fact]
    public async Task A_file_being_written_by_twinpanel_is_ignored()
    {
        using var p = new Pair();
        p.Write(p.Left, "gros.iso.twinpanel-part", "…", T0);

        var result = await p.RunAsync();

        Assert.Empty(result.Copied);
        Assert.False(File.Exists(Path.Combine(p.Right, "gros.iso.twinpanel-part")));
    }

    [Fact]
    public void Other_folders_start_from_scratch_but_renaming_keeps_the_memory()
    {
        using var dir = new TempDir();
        var store = new AutoSyncStateStore(dir.Path);
        var a = new SyncProfile { Name = "a", Left = @"C:\x", Right = @"D:\y" };

        Assert.Equal(store.FileOf(a), store.FileOf(a with { Name = "b", IntervalMinutes = 5 }));
        Assert.NotEqual(store.FileOf(a), store.FileOf(a with { Right = @"D:\z" }));
        Assert.Null(store.Load(a));
    }
}
