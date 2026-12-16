// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using TwinPanel.Core;
using TwinPanel.Core.Navigation;

namespace TwinPanel.App.Views;

/// <summary>
/// Champ de chemin : Tab complète le nom du dossier (Maj+Tab revient), bouton « … » pour choisir un dossier.
/// Rien à compléter : Tab passe à la case suivante, comme d'habitude.
/// </summary>
public static class PathField
{
    private sealed class Field(bool multiple)
    {
        public PathCompletion Completion { get; } = new();
        /// <summary>Plusieurs chemins séparés par « ; » : seul le dernier est complété.</summary>
        public bool Multiple { get; } = multiple;
    }

    private static readonly ConditionalWeakTable<TextBox, Field> s_fields = [];

    /// <summary>
    /// Sous-dossiers d'un dossier de serveur (chemin du panneau, « sftp://… ») : branché par la fenêtre principale.
    /// Null ou connexion fermée : pas de complétion sur les serveurs.
    /// </summary>
    public static Func<string, CancellationToken, Task<IReadOnlyList<string>>>? RemoteFolders { get; set; }

    /// <summary>Active la complétion par Tab sur cette case.</summary>
    public static void Attach(TextBox box, bool multiple = false)
    {
        if (s_fields.TryGetValue(box, out _)) return;
        s_fields.Add(box, new Field(multiple));
        // En tunnel : avant que la case ou la fenêtre ne s'occupe de Tab.
        box.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
    }

    /// <summary>Cette case complète-t-elle les chemins ? (la fenêtre principale lui laisse alors la touche Tab).</summary>
    public static bool Owns(object? source) =>
        source is Visual v && Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<TextBox>(v, includeSelf: true) is { } box
        && s_fields.TryGetValue(box, out _);

    /// <summary>Case + bouton « … » à sa droite (fenêtres construites par le code).</summary>
    public static Control WithBrowse(TextBox box, string title)
    {
        Attach(box);
        var browse = new Button { Content = "…", Padding = new Thickness(10, 4), VerticalAlignment = VerticalAlignment.Stretch, Margin = new Thickness(6, 0, 0, 0) };
        ToolTip.SetTip(browse, L.T("Choisir un dossier… (Tab dans la case : compléter le nom)"));
        browse.Click += async (_, _) => await BrowseAsync(box, title);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        grid.Children.Add(box);
        Grid.SetColumn(browse, 1);
        grid.Children.Add(browse);
        return grid;
    }

    /// <summary>Dossiers des serveurs pour la fenêtre de choix du bouton « … » : branché par la fenêtre principale.</summary>
    public static IRemoteFolderAccess? RemoteAccess { get; set; }

    /// <summary>Favoris (nom, chemin) montrés à gauche de la fenêtre de choix : branché par la fenêtre principale.</summary>
    public static Func<IReadOnlyList<(string Name, string Path)>>? Favorites { get; set; }

    /// <summary>Dossier où s'ouvre la fenêtre de choix quand la case est vide (celui du panneau actif).</summary>
    public static Func<string?>? DefaultFolder { get; set; }

    /// <summary>
    /// Bouton « … » : la fenêtre de choix de TwinPanel, ouverte sur le dossier déjà écrit (sur le PC ou sur un serveur) ;
    /// on y passe d'un disque à un favori ou à un serveur.
    /// </summary>
    public static async Task BrowseAsync(TextBox box, string title)
    {
        if (TopLevel.GetTopLevel(box) is not Window owner) return;
        if (await FolderPicker.PickAsync(owner, RemoteAccess, box.Text, title) is { } chosen) Put(box, chosen);
    }

    /// <summary>Choix d'un dossier du PC seulement (Options : dossiers de départ, de travail…).</summary>
    public static Task<string?> PickLocalAsync(Window owner, string? start, string title) =>
        FolderPicker.PickAsync(owner, null, start, title);

    private static void Put(TextBox box, string path)
    {
        box.Text = path;
        box.CaretIndex = path.Length;
        box.Focus();
    }

    private static async void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Tab || sender is not TextBox box || !s_fields.TryGetValue(box, out var field)) return;
        if (e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Shift)) return;
        bool backward = e.KeyModifiers == KeyModifiers.Shift;
        // Toujours pris ici : la réponse d'un serveur arrive plus tard ; sans rien à compléter, on passe soi-même à la case suivante.
        e.Handled = true;
        var text = box.Text ?? string.Empty;
        int cut = field.Multiple ? text.LastIndexOf(';') + 1 : 0;
        var completion = field.Completion;
        string? next;
        try { next = await completion.NextAsync(text[cut..].TrimStart(), backward, ListFoldersAsync); }
        catch (OperationCanceledException) { next = null; }
        if ((box.Text ?? string.Empty) != text) return; // on a tapé entre-temps
        if (next is null)
        {
            completion.Reset();
            TopLevel.GetTopLevel(box)?.FocusManager?.TryMoveFocus(backward ? NavigationDirection.Previous : NavigationDirection.Next);
            return;
        }
        next = text[..cut] + next;
        box.Text = next;
        box.ClearSelection();
        box.CaretIndex = next.Length;
    }

    private static async Task<IReadOnlyList<string>> ListFoldersAsync(string folder, CancellationToken ct)
    {
        if (TwinPanel.Core.Remote.PanelRemotePath.TryParse(folder, out _))
            return RemoteFolders is { } remote ? await remote(folder, ct) : [];
        return await Task.Run(() => PathCompletion.LocalFolders(folder), ct);
    }
}
