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
    public void The_commands_panel_never_crushes_the_terminal()
    {
        Assert.Equal(420, TerminalCommandsWidth.ToApply(420, 0));
        Assert.Equal(420, TerminalCommandsWidth.ToApply(420, 1300));
        Assert.Equal(700 - TerminalCommandsWidth.MinTerminal, TerminalCommandsWidth.ToApply(600, 700));
        Assert.Equal(TerminalCommandsWidth.Min, TerminalCommandsWidth.ToApply(50, 1300));
        Assert.Equal(TerminalCommandsWidth.Default, TerminalCommandsWidth.ToApply(double.NaN, 1300));
    }
}
