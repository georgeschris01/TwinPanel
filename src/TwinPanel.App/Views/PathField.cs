// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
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

    /// <summary>
    /// Bouton « … » : un chemin de serveur ouvre la fenêtre de choix de TwinPanel (dossiers du serveur) ;
    /// sinon la fenêtre de choix de dossier du système, ouverte sur le dossier déjà écrit (ou le plus proche qui existe).
    /// </summary>
    public static async Task BrowseAsync(TextBox box, string title)
    {
        if (TwinPanel.Core.Remote.PanelRemotePath.TryParse((box.Text ?? string.Empty).Trim().Trim('"'), out var remote)
            && RemoteAccess is { } access && TopLevel.GetTopLevel(box) is Window owner)
        {
            if (await RemoteFolderPicker.PickAsync(owner, access, remote, title) is { } chosen) Put(box, chosen);
            return;
        }
        if (TopLevel.GetTopLevel(box)?.StorageProvider is not { CanPickFolder: true } storage) return;
        IStorageFolder? start = null;
        if (ExistingFolder(box.Text) is { } folder)
        {
            try { start = await storage.TryGetFolderFromPathAsync(folder); }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException) { start = null; }
        }
        var picked = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false, SuggestedStartLocation = start });
        if (picked.Count == 0 || picked[0].TryGetLocalPath() is not { Length: > 0 } path) return;
        Put(box, path);
    }

    private static void Put(TextBox box, string path)
    {
        box.Text = path;
        box.CaretIndex = path.Length;
        box.Focus();
    }

    /// <summary>Le dossier écrit, ou son parent le plus proche qui existe sur le PC ; null pour un serveur ou rien d'utilisable.</summary>
    internal static string? ExistingFolder(string? text)
    {
        var path = Environment.ExpandEnvironmentVariables((text ?? string.Empty).Trim().Trim('"'));
        if (path.Length == 0 || TwinPanel.Core.Remote.PanelRemotePath.TryParse(path, out _)) return null;
        try
        {
            if (!Path.IsPathRooted(path)) return null;
            for (var dir = path; !string.IsNullOrEmpty(dir); dir = Path.GetDirectoryName(dir))
                if (Directory.Exists(dir)) return dir;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException) { }
        return null;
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
