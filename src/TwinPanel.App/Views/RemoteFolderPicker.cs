// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using TwinPanel.App.Services;
using TwinPanel.Core;
using TwinPanel.Core.Remote;

namespace TwinPanel.App.Views;

/// <summary>Accès aux dossiers d'un serveur pour la fenêtre de choix (branché par la fenêtre principale).</summary>
public interface IRemoteFolderAccess
{
    /// <summary>
    /// Rouvre la connexion si elle a été fermée (mêmes identifiants, questions éventuelles) et rend le chemin
    /// à utiliser (le nom court peut changer) ; null si l'utilisateur annule. Erreur : IOException avec un message clair.
    /// </summary>
    Task<string?> OpenAsync(string panelPath, CancellationToken ct);

    /// <summary>Noms des sous-dossiers (reconnexion automatique si la connexion a été coupée).</summary>
    Task<IReadOnlyList<string>> ListFoldersAsync(string panelPath, CancellationToken ct);

    Task CreateFolderAsync(string panelPath, CancellationToken ct);
}

/// <summary>
/// Choix d'un dossier sur un serveur : chemin cliquable en haut, sous-dossiers dessous, un dossier lu à la fois.
/// Double-clic ou Entrée : entrer ; Retour arrière : remonter ; « Choisir » prend le dossier affiché.
/// </summary>
public sealed class RemoteFolderPicker : Window
{
    private readonly IRemoteFolderAccess _access;
    private readonly WrapPanel _crumbs = new() { Orientation = Orientation.Horizontal };
    private readonly ListBox _list = new() { MinHeight = 260 };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Classes = { "subtle" } };
    private readonly TextBlock _chosen = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button _up, _create, _choose;
    private PanelRemotePath _place;
    private IReadOnlyList<string> _folders = [];
    private CancellationTokenSource? _cts;
    private bool _ready;

    private RemoteFolderPicker(IRemoteFolderAccess access, PanelRemotePath start, string title)
    {
        _access = access;
        _place = start;
        Title = title;
        Width = 600;
        Height = 520;
        MinWidth = 420;
        MinHeight = 360;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Bind(BackgroundProperty, this.GetResourceObservable("AppBackground"));

        _up = IconButton("IconUp", L.T("Dossier parent (Retour arrière)"));
        _up.Click += async (_, _) => await GoUpAsync();
        _create = new Button { Content = L.T("Nouveau dossier…"), MinWidth = 120 };
        _create.Click += async (_, _) => await CreateAsync();
        _choose = new Button { Content = L.T("Choisir"), MinWidth = 100, Classes = { "accent" } };
        _choose.Click += (_, _) => { if (_ready) Close(_place.ToString()); };
        var cancel = new Button { Content = L.T("Annuler"), MinWidth = 90, IsCancel = true };
        cancel.Click += (_, _) => Close(null);

        _list.DoubleTapped += async (_, e) =>
        {
            if (Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<ListBoxItem>(e.Source as Visual, includeSelf: true) is not null)
                await EnterSelectedAsync();
        };
        // En tunnel : la liste ne doit pas prendre Entrée ni Retour arrière pour elle.
        AddHandler(KeyDownEvent, async (_, e) =>
        {
            if (e.Source is TextBox) return;
            if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && _list.SelectedItem is not null) { e.Handled = true; await EnterSelectedAsync(); }
            else if (e.Key == Key.Back && e.KeyModifiers == KeyModifiers.None) { e.Handled = true; await GoUpAsync(); }
            else if (e.Key == Key.Escape) { e.Handled = true; Close(null); }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);

        var top = new DockPanel();
        DockPanel.SetDock(_up, Dock.Left);
        _up.Margin = new Thickness(0, 0, 8, 0);
        top.Children.Add(_up);
        top.Children.Add(_crumbs);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(_choose);
        buttons.Children.Add(cancel);
        var bottom = new DockPanel();
        DockPanel.SetDock(_create, Dock.Left);
        bottom.Children.Add(_create);
        bottom.Children.Add(buttons);

        var root = new DockPanel { Margin = new Thickness(16) };
        foreach (var (control, dock) in new (Control, Dock)[] { (top, Dock.Top), (bottom, Dock.Bottom), (_chosen, Dock.Bottom), (_status, Dock.Bottom) })
        {
            DockPanel.SetDock(control, dock);
            control.Margin = dock == Dock.Top ? new Thickness(0, 0, 0, 10) : new Thickness(0, 8, 0, 0);
            root.Children.Add(control);
        }
        root.Children.Add(_list);
        Content = root;
        SetBusy(true, L.T("Connexion…"));
        Opened += async (_, _) => await StartAsync();
        Closed += (_, _) => _cts?.Cancel();
    }

    /// <summary>Ouvre la fenêtre sur le chemin de serveur écrit ; rend le dossier choisi (« sftp://… ») ou null.</summary>
    public static Task<string?> PickAsync(Window owner, IRemoteFolderAccess access, PanelRemotePath start, string title) =>
        new RemoteFolderPicker(access, start, title).ShowDialog<string?>(owner);

    private async Task StartAsync()
    {
        var ct = NewToken();
        string? opened;
        try { opened = await _access.OpenAsync(_place.ToString(), ct); }
        catch (OperationCanceledException) { return; }
        catch (Exception ex) when (ex is not OutOfMemoryException) // erreur du serveur ou du réseau : message affiché, la fenêtre reste utilisable
        {
            SetBusy(false, ex.Message, error: true);
            return;
        }
        if (opened is null || !PanelRemotePath.TryParse(opened, out var place)) { Close(null); return; }
        _place = place;

        // Une destination pas encore créée : on s'ouvre sur le dossier qui la contiendra.
        string? lastError = null;
        foreach (var candidate in RemoteFolderPick.StartCandidates(place.Path))
        {
            try
            {
                await ShowAsync(place.WithPath(candidate), ct);
                return;
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) when (ex is not OutOfMemoryException) { lastError = ex.Message; } // dossier illisible : on essaie son parent
        }
        SetBusy(false, lastError ?? L.T("Impossible de lire ce serveur."), error: true);
    }

    /// <summary>Lit le dossier et l'affiche ; en cas d'erreur, l'exception remonte et l'affichage ne change pas.</summary>
    private async Task ShowAsync(PanelRemotePath place, CancellationToken ct)
    {
        SetBusy(true, L.T("Lecture…"));
        var names = RemoteFolderPick.Folders(await _access.ListFoldersAsync(place.ToString(), ct));
        ct.ThrowIfCancellationRequested();
        _place = place;
        _folders = names;
        _list.ItemsSource = names.Select(FolderItem).ToList();
        if (names.Count > 0) _list.SelectedIndex = 0;
        _crumbs.Children.Clear();
        var segments = RemoteFolderPick.Segments(place.Session, place.Path);
        for (int i = 0; i < segments.Count; i++)
        {
            if (i > 0) _crumbs.Children.Add(new TextBlock { Text = "›", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0), Classes = { "subtle" } });
            var segment = segments[i];
            var b = new Button { Content = segment.Label, Padding = new Thickness(6, 2), MinHeight = 0, Background = Brushes.Transparent };
            if (i == segments.Count - 1) b.FontWeight = FontWeight.SemiBold;
            b.Click += async (_, _) => await GoAsync(place.WithPath(segment.Path));
            _crumbs.Children.Add(b);
        }
        _chosen.Text = L.F("Dossier choisi : {0}", place.ToString());
        SetBusy(false, names.Count == 0 ? L.T("Aucun sous-dossier ici.") : L.F("{0} sous-dossier(s)", names.Count));
        _list.Focus();
    }

    /// <summary>Va dans un autre dossier ; s'il est illisible, on reste où l'on est avec le message.</summary>
    private async Task GoAsync(PanelRemotePath place)
    {
        var ct = NewToken();
        try { await ShowAsync(place, ct); }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is not OutOfMemoryException) // erreur du serveur ou du réseau : message affiché, la fenêtre reste utilisable
        {
            SetBusy(false, ex.Message, error: true);
        }
    }

    private Task EnterSelectedAsync() =>
        _ready && _list.SelectedItem is ListBoxItem { Tag: string name } ? GoAsync(_place.WithPath(RemotePath.Combine(_place.Path, name))) : Task.CompletedTask;

    private Task GoUpAsync() =>
        _ready && RemotePath.Parent(_place.Path) is { } parent ? GoAsync(_place.WithPath(parent)) : Task.CompletedTask;

    private async Task CreateAsync()
    {
        if (!_ready) return;
        var name = await new DialogService(this).PromptAsync(L.T("Nouveau dossier"), L.F("Nom du nouveau dossier dans {0} :", _place.ToString()));
        if (name is null) return;
        if (RemoteFolderPick.CheckNewName(name, _folders) is { } problem) { SetBusy(false, problem, error: true); return; }
        var target = _place.WithPath(RemotePath.Combine(_place.Path, name.Trim()));
        var ct = NewToken();
        try
        {
            SetBusy(true, L.T("Création du dossier…"));
            await _access.CreateFolderAsync(target.ToString(), ct);
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex) when (ex is not OutOfMemoryException) // erreur du serveur ou du réseau : message affiché, la fenêtre reste utilisable
        {
            SetBusy(false, ex.Message, error: true);
            return;
        }
        await GoAsync(target); // on entre dans le dossier créé : « Choisir » le prend
    }

    private CancellationToken NewToken()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        return _cts.Token;
    }

    private void SetBusy(bool busy, string message, bool error = false)
    {
        _ready = !busy && _place.Session is { Length: > 0 } && _crumbs.Children.Count > 0;
        _list.IsEnabled = _create.IsEnabled = _choose.IsEnabled = _ready;
        _up.IsEnabled = _ready && RemotePath.Parent(_place.Path) is not null;
        _status.Text = message;
        // Pas de couleur nulle (elle donnerait du noir) : on enlève la couleur et le style « subtle » reprend.
        if (error) _status.Foreground = Brushes.IndianRed;
        else _status.ClearValue(TextBlock.ForegroundProperty);
        _status.Classes.Set("subtle", !error);
    }

    private static ListBoxItem FolderItem(string name)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (Application.Current?.TryGetResource("IconFolder", null, out var g) == true && g is Geometry icon)
            row.Children.Add(new PathIcon { Data = icon, Width = 14, Height = 14, Foreground = new SolidColorBrush(Color.Parse("#F2B84B")) });
        row.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
        return new ListBoxItem { Content = row, Tag = name };
    }

    private static Button IconButton(string key, string tip)
    {
        var b = new Button { Padding = new Thickness(8, 4) };
        if (Application.Current?.TryGetResource(key, null, out var g) == true && g is Geometry icon)
            b.Content = new PathIcon { Data = icon, Width = 14, Height = 14 };
        ToolTip.SetTip(b, tip);
        return b;
    }
}
