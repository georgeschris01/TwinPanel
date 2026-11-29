// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using TwinPanel.Core.Settings;
using TwinPanel.Core.Terminal;
using Xunit;

namespace TwinPanel.Core.Tests;

public class TerminalTabRulesTests
{
    [Theory]
    [InlineData("", "srv", 1, "srv")]
    [InlineData("", "srv", 2, "srv (2)")]
    [InlineData("Sauvegardes", "srv", 2, "Sauvegardes")]
    public void The_chosen_name_wins_over_the_automatic_one(string custom, string automatic, int copy, string expected) =>
        Assert.Equal(expected, TerminalTabRules.Title(custom, automatic, copy));

    [Theory]
    [InlineData("  Mon serveur ", "srv", "Mon serveur")]
    [InlineData("   ", "srv", "")]
    [InlineData("srv (2)", "srv (2)", "")]
    public void An_empty_or_unchanged_name_gives_back_the_automatic_one(string typed, string automatic, string expected) =>
        Assert.Equal(expected, TerminalTabRules.CustomName(typed, automatic));

    [Fact]
    public void Pinned_tabs_stay_at_the_start()
    {
        Assert.Equal(2, TerminalTabRules.InsertIndex([true, true, false], pinned: true));
        Assert.Equal(3, TerminalTabRules.InsertIndex([true, true, false], pinned: false));
        Assert.Equal(0, TerminalTabRules.InsertIndex([], pinned: true));
        Assert.Equal(1, TerminalTabRules.IndexAfterPinChange([true, false, false]));
        Assert.Equal(0, TerminalTabRules.IndexAfterPinChange([false, false]));
    }

    [Fact]
    public void Name_pin_and_width_survive_a_restart()
    {
        var settings = new AppSettings
        {
            OpenTerminals = new SavedTerminals { Tabs = [new SavedTerminalTab { CustomName = "Sauvegardes", Pinned = true }] },
        };
        settings.Terminal.CommandsPanelWidth = 420;
        var back = System.Text.Json.JsonSerializer.Deserialize<AppSettings>(System.Text.Json.JsonSerializer.Serialize(settings))!;
        Assert.Equal("Sauvegardes", back.OpenTerminals!.Tabs[0].CustomName);
        Assert.True(back.OpenTerminals.Tabs[0].Pinned);
        Assert.Equal(420, back.Terminal.CommandsPanelWidth);
        // Réglages d'avant : nom automatique, pas d'épingle, largeur habituelle.
        var old = System.Text.Json.JsonSerializer.Deserialize<AppSettings>("""{"Terminal":{},"OpenTerminals":{"Tabs":[{}]}}""")!;
        Assert.Equal(string.Empty, old.OpenTerminals!.Tabs[0].CustomName);
        Assert.False(old.OpenTerminals.Tabs[0].Pinned);
        Assert.Equal(TerminalCommandsWidth.Default, old.Terminal.CommandsPanelWidth);
    }

    [Fact]
    public void A_terminal_comes_back_to_the_first_folder_that_still_exists()
    {
        string[] there = ["départ", "maison"];
        Assert.Equal("départ", TerminalTabRules.StartFolder(there.Contains, "parti", "départ", "maison"));
        Assert.Equal("maison", TerminalTabRules.StartFolder(there.Contains, null, "", "maison"));
        Assert.Equal("ailleurs", TerminalTabRules.StartFolder(_ => false, "parti", "ailleurs"));
    }

    [Fact]
    public void Only_the_program_started_by_TwinPanel_can_tell_its_folder()
    {
        var e = new TerminalEmulator(40, 5) { FolderKey = "CLE" };
        e.Feed("\u001b]7717;AUTRE;C:\\Faux\u001b\\"u8);
        e.Feed("\u001b]7717;CLEF;C:\\Faux\u001b\\"u8);
        Assert.Null(e.ReportedFolder);
        e.Feed("\u001b]7717;CLE;E:\\Films été 日\u001b\\"u8);
        Assert.Equal("E:\\Films été 日", e.ReportedFolder);
        e.Feed("\u001b]7717;CLE;\u0007"u8);
        Assert.Equal("E:\\Films été 日", e.ReportedFolder);
        var none = new TerminalEmulator(40, 5);
        none.Feed("\u001b]7717;;C:\\Faux\u0007"u8);
        Assert.Null(none.ReportedFolder);
    }

    [Fact]
    public void The_usual_prompt_is_kept()
    {
        Assert.Equal("$e]7717;K;$P$e\\$P$G", TerminalShells.CmdPrompt("K", null));
        Assert.EndsWith("$T$G", TerminalShells.CmdPrompt("K", "$T$G"), StringComparison.Ordinal);
        Assert.DoesNotContain("\"", TerminalShells.PowerShellPrompt("K"), StringComparison.Ordinal);
    }

    [WindowsFact]
    public void PowerShell_and_cmd_tell_the_folder_they_are_in()
    {
        if (!OperatingSystem.IsWindows()) return;
        var root = Directory.CreateTempSubdirectory("tp-dossier-").FullName;
        var sub = Directory.CreateDirectory(Path.Combine(root, "dos é")).FullName;
        try
        {
            foreach (var shell in new[] { TerminalShell.PowerShell, TerminalShell.Cmd })
            {
                using var session = new TerminalSession(TerminalShells.Connect(new TerminalSettings { IntegratedShell = shell }, root, 100, 20), 100, 20);
                session.Start();
                Assert.True(SpinWait.SpinUntil(() => session.CurrentDirectory == root, 20_000), $"{shell} : {session.CurrentDirectory}");
                session.Send("cd \"dos é\"\r");
                Assert.True(SpinWait.SpinUntil(() => session.CurrentDirectory == sub, 20_000), $"{shell} : {session.CurrentDirectory}");
                session.Send("exit\r");
                Assert.True(SpinWait.SpinUntil(() => session.IsClosed, 20_000));
                Assert.Equal(sub, session.CurrentDirectory);
            }
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    [LinuxFact]
    public void Under_linux_the_folder_of_the_shell_is_read_and_kept_after_exit()
    {
        if (!OperatingSystem.IsLinux()) return;
        var root = Directory.CreateTempSubdirectory("tp-dossier-").FullName;
        var sub = Directory.CreateDirectory(Path.Combine(root, "dos é")).FullName;
        try
        {
            using var session = new TerminalSession(TerminalShells.Connect(new TerminalSettings(), root, 100, 20), 100, 20);
            session.Start();
            Assert.True(SpinWait.SpinUntil(() => session.CurrentDirectory == root, 10_000), session.CurrentDirectory);
            session.Send("cd 'dos é'\n");
            Assert.True(SpinWait.SpinUntil(() => session.CurrentDirectory == sub, 10_000), session.CurrentDirectory);
            session.Send("exit\n");
            Assert.True(SpinWait.SpinUntil(() => session.IsClosed, 10_000));
            Assert.Equal(sub, session.CurrentDirectory);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void The_commands_panel_never_crushes_the_terminal()
    {
        Assert.Equal(420, TerminalCommandsWidth.ToApply(420, 0));
        Assert.Equal(420, TerminalCommandsWidth.ToApply(420, 1300));
        Assert.Equal(700 - TerminalCommandsWidth.MinTerminal, TerminalCommandsWidth.ToApply(600, 700));
        Assert.Equal(TerminalCommandsWidth.Min, TerminalCommandsWidth.ToApply(50, 1300));
        Assert.Equal(TerminalCommandsWidth.Default, TerminalCommandsWidth.ToApply(double.NaN, 1300));
    }
}
