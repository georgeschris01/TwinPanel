// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using TwinPanel.Core.Journal;

namespace TwinPanel.Core.Tests;

/// <summary>Journal des opérations : enregistrement, durée de conservation, recherche et annulation.</summary>
public class OperationJournalTests
{
    private static OperationJournal NewJournal(TempDir dir, Func<DateTimeOffset>? now = null) =>
        new(Path.Combine(dir.Path, OperationJournal.FileName), now);

    [Fact]
    public void Une_operation_est_notee_au_debut_puis_a_la_fin()
    {
        using var dir = new TempDir();
        var journal = NewJournal(dir);
        var entry = new JournalEntry { Kind = JournalKind.Move, Items = [@"D:\a\photo.jpg"], Destination = @"D:\b" };

        journal.Begin(entry);
        var during = Assert.Single(journal.Load());
        Assert.Equal(JournalResult.Running, during.Result);
        Assert.False(during.Interrupted); // c'est cette fenêtre qui la fait

        journal.Finish(entry, JournalResult.Failed, "Disque plein");
        var after = Assert.Single(journal.Load());
        Assert.Equal(JournalResult.Failed, after.Result);
        Assert.Equal("Disque plein", after.Error);
        Assert.NotNull(after.Finished);
    }

    [Fact]
    public void Une_operation_restee_en_cours_apres_un_arret_est_non_terminee()
    {
        using var dir = new TempDir();
        NewJournal(dir).Begin(new JournalEntry { Kind = JournalKind.Copy, Items = ["x"] });
        var reopened = NewJournal(dir); // TwinPanel relancé
        Assert.True(Assert.Single(reopened.Load()).Interrupted);
    }

    [Fact]
    public void Les_operations_de_plus_de_90_jours_sont_effacees_du_fichier()
    {
        using var dir = new TempDir();
        var now = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
        var journal = NewJournal(dir, () => now);
        journal.Record(new JournalEntry { Kind = JournalKind.CreateFolder, Items = ["vieux"], Time = now.AddDays(-91) });
        journal.Record(new JournalEntry { Kind = JournalKind.CreateFolder, Items = ["récent"], Time = now.AddDays(-89) });

        var kept = Assert.Single(journal.Load());
        Assert.Equal("récent", kept.Items[0]);
        Assert.Single(File.ReadAllLines(journal.FilePath)); // le fichier a été raccourci
    }

    [Fact]
    public void Une_ligne_abimee_est_ignoree()
    {
        using var dir = new TempDir();
        var journal = NewJournal(dir);
        journal.Record(new JournalEntry { Kind = JournalKind.Delete, Items = ["a"] });
        File.AppendAllText(journal.FilePath, "{\"Id\":\"coupé en plein");
        Assert.Single(journal.Load());
    }

    [Fact]
    public void Le_plus_recent_vient_en_premier_et_Ctrl_Z_prend_le_dernier_annulable()
    {
        using var dir = new TempDir();
        var t = new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero);
        var journal = NewJournal(dir, () => t);
        var move = new JournalEntry { Kind = JournalKind.Move, Moves = [new("a", "b")], Time = t.AddMinutes(1) };
        var delete = new JournalEntry { Kind = JournalKind.Delete, Items = ["c"], Time = t.AddMinutes(2) };
        journal.Record(move);
        journal.Record(delete);

        Assert.Equal(delete.Id, journal.Load()[0].Id);
        Assert.Equal(move.Id, journal.LastUndoable()?.Id); // la suppression ne s'annule pas
    }

    [Fact]
    public void Une_annulation_est_notee_et_l_operation_ne_peut_plus_etre_annulee()
    {
        using var dir = new TempDir();
        var journal = NewJournal(dir);
        journal.Record(new JournalEntry { Kind = JournalKind.Rename, Moves = [new("a", "b")] });
        var original = journal.LastUndoable()!;

        var undo = journal.MarkUndone(original, ["a"], null);

        Assert.Null(journal.LastUndoable());
        var all = journal.Load();
        Assert.Contains(all, e => e.Id == original.Id && e.UndoneAt is not null);
        Assert.Contains(all, e => e.Id == undo.Id && e.Kind == JournalKind.Undo && e.UndoOf == original.Id);
    }

    [Fact]
    public void La_recherche_ignore_majuscules_et_accents_et_trouve_les_serveurs()
    {
        var e = new JournalEntry
        {
            Kind = JournalKind.Move, SourceServer = "emby-root", TargetServer = "emby-root",
            Items = ["sftp://emby-root/media/clip/2024/Clara Luciani"], Destination = "sftp://emby-root/media/clip/2023",
        };
        Assert.True(JournalText.Matches(e, "luciani", JournalCategory.All, null));
        Assert.True(JournalText.Matches(e, "CLARA 2023", JournalCategory.All, null));
        Assert.True(JournalText.Matches(e, "emby", JournalCategory.CopyMove, null));
        Assert.False(JournalText.Matches(e, "luciani", JournalCategory.Delete, null));
        Assert.False(JournalText.Matches(e, "inconnu", JournalCategory.All, null));

        var accents = new JournalEntry { Kind = JournalKind.Trash, Items = [@"D:\Été\photo.jpg"] };
        Assert.True(JournalText.Matches(accents, "ete", JournalCategory.Delete, null));
    }

    [Fact]
    public void Le_filtre_de_periode_ecarte_les_plus_anciennes()
    {
        var now = DateTimeOffset.Now;
        var e = new JournalEntry { Kind = JournalKind.Copy, Items = ["a"], Time = now.AddDays(-10) };
        Assert.True(JournalText.Matches(e, null, JournalCategory.All, now.AddDays(-30)));
        Assert.False(JournalText.Matches(e, null, JournalCategory.All, now.AddDays(-7)));
    }

    [Fact]
    public void Le_resume_dit_ce_qui_s_est_passe()
    {
        var move = new JournalEntry { Kind = JournalKind.Move, Items = ["sftp://s/clip/2024/Clara Luciani"], Destination = "sftp://s/clip/2023" };
        Assert.Contains("Clara Luciani", JournalText.Summary(move));
        Assert.Contains("sftp://s/clip/2023", JournalText.Summary(move));

        var rename = new JournalEntry { Kind = JournalKind.Rename, Result = JournalResult.Done, Items = [@"D:\a.txt"], Moves = [new(@"D:\a.txt", @"D:\b.txt")] };
        Assert.Contains("b.txt", JournalText.Summary(rename));
        Assert.Contains("Ctrl+Z", JournalText.Details(rename));
    }

    [Fact]
    public void Parent_et_nom_d_un_chemin_du_PC_ou_d_un_serveur()
    {
        Assert.Equal("Clara Luciani", JournalUndo.NameOf("sftp://s/media/Clara Luciani"));
        Assert.Equal("sftp://s/media", JournalUndo.ParentOf("sftp://s/media/Clara Luciani"));
        Assert.Equal("sftp://s/", JournalUndo.ParentOf("sftp://s/media"));
        Assert.Equal("a.txt", JournalUndo.NameOf(Path.Combine("dossier", "a.txt")));
    }

    [Fact]
    public void Aller_a_l_emplacement_ouvre_l_arrivee_d_un_deplacement_et_le_dossier_d_un_renommage()
    {
        var move = new JournalEntry { Kind = JournalKind.Move, Items = ["sftp://s/clip/2024/Clara Luciani"], Destination = "sftp://s/clip/2023" };
        Assert.Equal(("sftp://s/clip/2023", "Clara Luciani"), JournalText.Location(move));

        var rename = new JournalEntry { Kind = JournalKind.Rename, Items = ["sftp://s/clip/a"], Moves = [new("sftp://s/clip/a", "sftp://s/clip/b")] };
        Assert.Equal(("sftp://s/clip", "b"), JournalText.Location(rename));
    }

    // ---- Annulation sur le disque ---------------------------------------------------------------------

    [Fact]
    public async Task Annuler_un_deplacement_remet_les_elements_a_leur_place()
    {
        using var dir = new TempDir();
        var src = dir.Dir("2024");
        var dst = dir.Dir("2023");
        dir.File(@"2023/Clara Luciani/clip.mkv");
        dir.File(@"2023/note.txt");
        var entry = new JournalEntry
        {
            Kind = JournalKind.Move, Result = JournalResult.Done,
            Moves = [new(Path.Combine(src, "Clara Luciani"), Path.Combine(dst, "Clara Luciani")), new(Path.Combine(src, "note.txt"), Path.Combine(dst, "note.txt"))],
        };

        var report = await JournalUndo.UndoAsync(entry, new LocalJournalPlace());

        Assert.Empty(report.Problems);
        Assert.Equal(2, report.Restored.Count);
        Assert.True(File.Exists(Path.Combine(src, "Clara Luciani", "clip.mkv")));
        Assert.True(File.Exists(Path.Combine(src, "note.txt")));
        Assert.False(Directory.Exists(Path.Combine(dst, "Clara Luciani")));
    }

    [Fact]
    public async Task Annuler_ne_remplace_jamais_un_element_revenu_a_l_ancienne_place()
    {
        using var dir = new TempDir();
        var moved = dir.File("b/a.txt", "déplacé");
        var back = dir.File("a/a.txt", "nouveau");
        var entry = new JournalEntry { Kind = JournalKind.Move, Result = JournalResult.Done, Moves = [new(back, moved)] };

        var report = await JournalUndo.UndoAsync(entry, new LocalJournalPlace());

        Assert.Empty(report.Restored);
        Assert.Single(report.Problems);
        Assert.Equal("nouveau", File.ReadAllText(back));
        Assert.Equal("déplacé", File.ReadAllText(moved));
    }

    [Fact]
    public async Task Un_element_qui_n_est_plus_a_l_arrivee_est_signale_et_les_autres_sont_remis()
    {
        using var dir = new TempDir();
        var here = dir.File("b/un.txt");
        var entry = new JournalEntry
        {
            Kind = JournalKind.Move, Result = JournalResult.Failed,
            Moves = [new(Path.Combine(dir.Path, "a", "un.txt"), here), new(Path.Combine(dir.Path, "a", "deux.txt"), Path.Combine(dir.Path, "b", "deux.txt"))],
        };

        var report = await JournalUndo.UndoAsync(entry, new LocalJournalPlace());

        Assert.Single(report.Restored);
        Assert.Contains("deux.txt", Assert.Single(report.Problems));
        Assert.True(File.Exists(Path.Combine(dir.Path, "a", "un.txt"))); // dossier d'origine recréé
    }

    [Fact]
    public async Task Annuler_des_noms_echanges_passe_par_des_noms_provisoires()
    {
        using var dir = new TempDir();
        var a = dir.File("x/a.txt", "était b");
        var b = dir.File("x/b.txt", "était a");
        // Renommage multiple : a → b et b → a.
        var entry = new JournalEntry { Kind = JournalKind.MultiRename, Result = JournalResult.Done, Moves = [new(a, b), new(b, a)] };

        var report = await JournalUndo.UndoAsync(entry, new LocalJournalPlace());

        Assert.Empty(report.Problems);
        Assert.Equal("était a", File.ReadAllText(a));
        Assert.Equal("était b", File.ReadAllText(b));
        Assert.Equal(2, Directory.GetFiles(Path.Combine(dir.Path, "x")).Length);
    }

    [Fact]
    public async Task Un_dossier_cree_n_est_retire_que_s_il_est_vide()
    {
        using var dir = new TempDir();
        var empty = dir.Dir("vide");
        var full = dir.Dir("plein");
        dir.File("plein/f.txt");

        var ok = await JournalUndo.UndoAsync(new JournalEntry { Kind = JournalKind.CreateFolder, Result = JournalResult.Done, Items = [empty] }, new LocalJournalPlace());
        var refused = await JournalUndo.UndoAsync(new JournalEntry { Kind = JournalKind.CreateFolder, Result = JournalResult.Done, Items = [full] }, new LocalJournalPlace());

        Assert.Single(ok.Restored);
        Assert.False(Directory.Exists(empty));
        Assert.Empty(refused.Restored);
        Assert.True(File.Exists(Path.Combine(full, "f.txt")));
    }

    [Fact]
    public async Task Un_fichier_cree_puis_modifie_n_est_pas_retire()
    {
        using var dir = new TempDir();
        var file = dir.File("nouveau.txt", "du texte");
        var report = await JournalUndo.UndoAsync(new JournalEntry { Kind = JournalKind.CreateFile, Result = JournalResult.Done, Items = [file] }, new LocalJournalPlace());
        Assert.Empty(report.Restored);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void Ce_qui_ne_s_annule_pas()
    {
        Assert.False(new JournalEntry { Kind = JournalKind.Delete, Items = ["a"], Result = JournalResult.Done }.CanUndo);
        Assert.False(new JournalEntry { Kind = JournalKind.Copy, Items = ["a"], Result = JournalResult.Done }.CanUndo);
        Assert.False(new JournalEntry { Kind = JournalKind.Move, Items = ["a"], Result = JournalResult.Done }.CanUndo); // rien à remettre
        Assert.False(new JournalEntry { Kind = JournalKind.Move, Moves = [new("a", "b")], Result = JournalResult.Running }.CanUndo);
        Assert.True(new JournalEntry { Kind = JournalKind.Move, Moves = [new("a", "b")], Result = JournalResult.Cancelled }.CanUndo);
    }
}
