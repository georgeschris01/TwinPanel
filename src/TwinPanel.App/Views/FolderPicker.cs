// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using TwinPanel.App.Services;
using TwinPanel.Core;
using TwinPanel.Core.Navigation;
using TwinPanel.Core.Remote;

namespace TwinPanel.App.Views;

/// <summary>Accès aux dossiers des serveurs pour la fenêtre de choix (branché par la fenêtre principale).</summary>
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

    /// <summary>Connexions enregistrées (et connexions rapides ouvertes), dans l'ordre de la barre des disques.</summary>
    IReadOnlyList<(Guid Id, string Label)> Servers();

    /// <summary>Ouvre la connexion (si besoin) et rend son dossier de départ (« sftp://… ») ; null si l'utilisateur annule.</summary>
    Task<string?> OpenServerAsync(Guid id, CancellationToken ct);
}

/// <summary>
/// Choix d'un dossier, sur le PC comme sur un serveur : endroits à gauche (favoris, dossiers habituels, disques, serveurs),
/// chemin cliquable et sous-dossiers à droite, un dossier lu à la fois.
/// Double-clic ou Entrée : entrer ; Retour arrière : remonter ; « Choisir » prend le dossier affiché.
/// </summary>
public sealed class FolderPicker : Window
{
    private readonly IRemoteFolderAccess? _access;
    private readonly string? _start;
    private readonly TextBox _pathBox = new() { PlaceholderText = L.T("Chemin du dossier (Entrée pour y aller)") };
    private readonly WrapPanel _crumbs = new() { Orientation = Orientation.Horizontal };
    private readonly StackPanel _places = new() { Spacing = 1 };
    private readonly ListBox _list = new() { MinHeight = 260 };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Classes = { "subtle" } };
    private readonly Button _up, _create, _choose;
    /// <summary>Dossier affiché : chemin du PC ou « sftp://… » ; vide tant que rien n'est lu.</summary>
    private string _current = string.Empty;
    private IReadOnlyList<FolderPick.Folder> _folders = [];
    private CancellationTokenSource? _cts;
    private bool _ready;

    private FolderPicker(IRemoteFolderAccess? access, string? start, string title)
    {
        _access = access;
        _start = start;
        Title = title;
        Width = 820;
        Height = 560;
        MinWidth = 560;
        MinHeight = 380;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Bind(BackgroundProperty, this.GetResourceObservable("AppBackground"));

        _up = IconButton("IconUp", L.T("Dossier parent (Retour arrière)"));
        _up.Click += async (_, _) => await GoUpAsync();
        _create = new Button { Content = L.T("Nouveau dossier…"), MinWidth = 120 };
        _create.Click += async (_, _) => await CreateAsync();
        _choose = new Button { Content = L.T("Choisir ce dossier"), MinWidth = 120, Classes = { "accent" } };
        _choose.Click += (_, _) => { if (_ready) Close(_current); };
        var cancel = new Button { Content = L.T("Annuler"), MinWidth = 90, IsCancel = true };
        cancel.Click += (_, _) => Close(null);
        PathField.Attach(_pathBox);

        _list.DoubleTapped += async (_, e) =>
        {
            if (Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<ListBoxItem>(e.Source as Visual, includeSelf: true) is not null)
                await EnterSelectedAsync();
        };
        // En tunnel : la liste ne doit pas prendre Entrée ni Retour arrière pour elle.
        AddHandler(KeyDownEvent, async (_, e) =>
        {
            if (e.Key == Key.Escape) { e.Handled = true; Close(null); return; }
            if (e.Source is Visual v && Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<TextBox>(v, includeSelf: true) is { } box)
            {
                if (box == _pathBox && e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None)
                {
                    e.Handled = true;
                    await GoAsync((_pathBox.Text ?? string.Empty).Trim().Trim('"'));
                }
                return;
            }
            if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && _list.SelectedItem is not null) { e.Handled = true; await EnterSelectedAsync(); }
            else if (e.Key == Key.Back && e.KeyModifiers == KeyModifiers.None) { e.Handled = true; await GoUpAsync(); }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);

        var pathRow = new DockPanel();
        DockPanel.SetDock(_up, Dock.Left);
        _up.Margin = new Thickness(0, 0, 8, 0);
        pathRow.Children.Add(_up);
        pathRow.Children.Add(_pathBox);
        var right = new DockPanel();
        DockPanel.SetDock(pathRow, Dock.Top);
        DockPanel.SetDock(_crumbs, Dock.Top);
        _crumbs.Margin = new Thickness(0, 6, 0, 6);
        right.Children.Add(pathRow);
        right.Children.Add(_crumbs);
        right.Children.Add(_list);

        var left = new Border
        {
            Child = new ScrollViewer { Content = _places, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled },
            Padding = new Thickness(0, 0, 10, 0),
            Margin = new Thickness(0, 0, 12, 0),
            BorderThickness = new Thickness(0, 0, 1, 0),
        };
        left.Bind(Border.BorderBrushProperty, left.GetResourceObservable("PanelBorder"));
        var middle = new Grid { ColumnDefinitions = new ColumnDefinitions("220,*") };
        middle.Children.Add(left);
        Grid.SetColumn(right, 1);
        middle.Children.Add(right);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(_choose);
        buttons.Children.Add(cancel);
        var bottom = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        DockPanel.SetDock(_create, Dock.Left);
        bottom.Children.Add(_create);
        bottom.Children.Add(buttons);

        var root = new DockPanel { Margin = new Thickness(16) };
        DockPanel.SetDock(bottom, Dock.Bottom);
        DockPanel.SetDock(_status, Dock.Bottom);
        _status.Margin = new Thickness(0, 8, 0, 0);
        root.Children.Add(bottom);
        root.Children.Add(_status);
        root.Children.Add(middle);
        Content = root;
        SetBusy(true, L.T("Lecture…"));
        Opened += async (_, _) => { await FillPlacesAsync(); await StartAsync(); };
        Closed += (_, _) => _cts?.Cancel();
    }

    /// <summary>
    /// Ouvre la fenêtre sur le chemin écrit (PC ou serveur ; vide : le dossier du panneau actif) ;
    /// rend le dossier choisi ou null. Sans accès aux serveurs : le PC seulement.
    /// </summary>
    public static Task<string?> PickAsync(Window owner, IRemoteFolderAccess? access, string? start, string title) =>
        new FolderPicker(access, start, title).ShowDialog<string?>(owner);

    // ---- Colonne de gauche ---------------------------------------------------------------------------------

    private async Task FillPlacesAsync()
    {
        var favorites = FolderPick.Favorites(PathField.Favorites?.Invoke() ?? [])
            .Where(f => _access is not null || !PanelRemotePath.TryParse(f.Path, out _)).ToList();
        var (standard, drives) = await Task.Run(() => (FolderPick.StandardFolders(), FolderPick.Drives(ReadDrives())));
        AddSection(L.T("Favoris"), "IconStar", favorites);
        AddSection(L.T("Dossiers"), "IconHome", standard);
        AddSection(OperatingSystem.IsWindows() ? L.T("Ce PC") : L.T("Disques"), "IconDrive", drives);
        if (_access is not null)
            AddSection(L.T("Serveurs"), "IconServer", [.. _access.Servers().Select(s => new FolderPick.Place(FolderPick.PlaceKind.Server, s.Label, s.Id.ToString()))]);
    }

    private static IEnumerable<(string, string)> ReadDrives()
    {
        foreach (var d in LocalDisks.Usable())
        {
            string label = string.Empty;
            try { if (d.IsReady) label = d.VolumeLabel; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // lecteur absent ou refusé : sans son nom
            yield return (d.Name, label);
        }
    }

    private void AddSection(string title, string icon, IReadOnlyList<FolderPick.Place> places)
    {
        if (places.Count == 0) return;
        _places.Children.Add(new TextBlock
        {
            Text = title.ToUpper(System.Globalization.CultureInfo.CurrentCulture),
            FontSize = 11,
            FontWeight = FontWeight.SemiBold,
            Margin = new Thickness(6, _places.Children.Count == 0 ? 0 : 12, 0, 4),
            Classes = { "subtle" },
        });
        foreach (var place in places)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            if (Glyph(icon) is { } g) row.Children.Add(new PathIcon { Data = g, Width = 14, Height = 14 });
            row.Children.Add(new TextBlock { Text = place.Label, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            var b = new Button
            {
                Content = row,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = Brushes.Transparent,
                Padding = new Thickness(6, 4),
            };
            ToolTip.SetTip(b, place.Kind == FolderPick.PlaceKind.Server ? place.Label : place.Path);
            b.Click += async (_, _) => await GoToPlaceAsync(place);
            _places.Children.Add(b);
        }
    }

    private async Task GoToPlaceAsync(FolderPick.Place place)
    {
        if (place.Kind != FolderPick.PlaceKind.Server) { await GoAsync(place.Path); return; }
        if (_access is null || !Guid.TryParse(place.Path, out var id)) return;
        var ct = NewToken();
        string? start;
        try
        {
            SetBusy(true, L.T("Connexion…"));
            start = await _access.OpenServerAsync(id, ct);
        }
        catch (OperationCanceledException) { SetBusy(false, string.Empty); return; }
        catch (Exception ex) when (ex is not OutOfMemoryException) // erreur du serveur ou du réseau : message affiché, la fenêtre reste utilisable
        {
            SetBusy(false, ex.Message, error: true);
            return;
        }
        if (start is null) { SetBusy(false, string.Empty); return; }
        await GoAsync(start, ct);
    }

    // ---- Dossier affiché -----------------------------------------------------------------------------------

    private async Task StartAsync()
    {
        var text = (_start ?? string.Empty).Trim().Trim('"');
        if (text.Length == 0) text = PathField.DefaultFolder?.Invoke() ?? string.Empty;
        if (PanelRemotePath.TryParse(text, out _) && _access is null) text = string.Empty;
        if (text.Length == 0) text = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var ct = NewToken();

        IReadOnlyList<string> candidates;
        if (PanelRemotePath.TryParse(text, out var remote))
        {
            string? opened;
            try
            {
                SetBusy(true, L.T("Connexion…"));
                opened = await _access!.OpenAsync(remote.ToString(), ct);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) when (ex is not OutOfMemoryException) // serveur fermé ou injoignable : on part du PC, avec le message
            {
                await GoAsync(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ct);
                SetBusy(false, ex.Message, error: true);
                return;
            }
            if (opened is null || !PanelRemotePath.TryParse(opened, out var place)) { Close(null); return; }
            candidates = [.. RemoteFolderPick.StartCandidates(place.Path).Select(p => place.WithPath(p).ToString())];
        }
        else candidates = FolderPick.StartCandidates(text);

        // Une destination pas encore créée : on s'ouvre sur le dossier qui la contiendra.
        string? lastError = null;
        foreach (var candidate in candidates)
        {
            try
            {
                await ShowAsync(candidate, ct);
                return;
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) when (ex is not OutOfMemoryException) { lastError = Message(ex); } // dossier illisible : on essaie son parent
        }
        SetBusy(false, lastError ?? L.T("Impossible de lire ce dossier."), error: true);
    }

    /// <summary>Lit le dossier et l'affiche ; en cas d'erreur, l'exception remonte et l'affichage ne change pas.</summary>
    private async Task ShowAsync(string target, CancellationToken ct)
    {
        SetBusy(true, L.T("Lecture…"));
        IReadOnlyList<FolderPick.Folder> folders;
        IReadOnlyList<FolderPick.Segment> segments;
        if (PanelRemotePath.TryParse(target, out var remote))
        {
            if (_access is null) throw new IOException(L.T("Les serveurs ne peuvent pas être choisis ici."));
            var opened = await _access.OpenAsync(target, ct);
            if (opened is null || !PanelRemotePath.TryParse(opened, out remote)) throw new OperationCanceledException();
            var names = RemoteFolderPick.Folders(await _access.ListFoldersAsync(remote.ToString(), ct));
            folders = [.. names.Select(n => new FolderPick.Folder(n, n.StartsWith('.')))];
            segments = [.. RemoteFolderPick.Segments(remote.Session, remote.Path).Select(s => new FolderPick.Segment(s.Label, remote.WithPath(s.Path).ToString()))];
            target = remote.ToString();
        }
        else
        {
            var full = Path.GetFullPath(Environment.ExpandEnvironmentVariables(target));
            folders = await Task.Run(() => FolderPick.LocalFolders(full), ct);
            segments = FolderPick.Segments(full);
            target = full;
        }
        ct.ThrowIfCancellationRequested();
        _current = target;
        _folders = folders;
        _list.ItemsSource = folders.Select(FolderItem).ToList();
        if (folders.Count > 0) _list.SelectedIndex = 0;
        _pathBox.Text = target;
        _crumbs.Children.Clear();
        for (int i = 0; i < segments.Count; i++)
        {
            if (i > 0) _crumbs.Children.Add(new TextBlock { Text = "›", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0), Classes = { "subtle" } });
            var segment = segments[i];
            var b = new Button { Content = segment.Label, Padding = new Thickness(6, 2), MinHeight = 0, Background = Brushes.Transparent };
            if (i == segments.Count - 1) b.FontWeight = FontWeight.SemiBold;
            b.Click += async (_, _) => await GoAsync(segment.Path);
            _crumbs.Children.Add(b);
        }
        SetBusy(false, folders.Count == 0 ? L.T("Aucun sous-dossier ici.") : L.F("{0} sous-dossier(s)", folders.Count));
        _list.Focus();
    }

    /// <summary>Va dans un autre dossier ; s'il est illisible, on reste où l'on est avec le message.</summary>
    private async Task GoAsync(string target, CancellationToken? token = null)
    {
        if (target.Length == 0) return;
        var ct = token ?? NewToken();
        try { await ShowAsync(target, ct); }
        catch (OperationCanceledException) { SetBusy(false, string.Empty); }
        catch (Exception ex) when (ex is not OutOfMemoryException) // erreur du disque, du serveur ou du réseau : message affiché, la fenêtre reste utilisable
        {
            SetBusy(false, Message(ex), error: true);
        }
    }

    private Task EnterSelectedAsync() =>
        _ready && _list.SelectedItem is ListBoxItem { Tag: string name } ? GoAsync(Child(name)) : Task.CompletedTask;

    private Task GoUpAsync() => _ready && ParentOf(_current) is { } parent ? GoAsync(parent) : Task.CompletedTask;

    private string Child(string name) =>
        PanelRemotePath.TryParse(_current, out var r) ? r.WithPath(RemotePath.Combine(r.Path, name)).ToString() : Path.Combine(_current, name);

    private static string? ParentOf(string path) =>
        PanelRemotePath.TryParse(path, out var r)
            ? RemotePath.Parent(r.Path) is { } p ? r.WithPath(p).ToString() : null
            : FolderPick.Parent(path);

    private async Task CreateAsync()
    {
        if (!_ready) return;
        var name = await new DialogService(this).PromptAsync(L.T("Nouveau dossier"), L.F("Nom du nouveau dossier dans {0} :", _current));
        if (name is null) return;
        bool remote = PanelRemotePath.TryParse(_current, out _);
        var existing = _folders.Select(f => f.Name);
        if ((remote ? RemoteFolderPick.CheckNewName(name, existing) : FolderPick.CheckNewName(name, existing)) is { } problem)
        {
            SetBusy(false, problem, error: true);
            return;
        }
        var target = Child(name.Trim());
        var ct = NewToken();
        try
        {
            SetBusy(true, L.T("Création du dossier…"));
            if (remote) await _access!.CreateFolderAsync(target, ct);
            else await Task.Run(() => Directory.CreateDirectory(target), ct);
        }
        catch (OperationCanceledException) { SetBusy(false, string.Empty); return; }
        catch (Exception ex) when (ex is not OutOfMemoryException) // disque, serveur ou réseau : message affiché, la fenêtre reste utilisable
        {
            SetBusy(false, Message(ex), error: true);
            return;
        }
        await GoAsync(target, ct); // on entre dans le dossier créé : « Choisir » le prend
    }

    private static string Message(Exception ex) => ex switch
    {
        UnauthorizedAccessException => L.T("Accès refusé à ce dossier."),
        DirectoryNotFoundException => L.T("Ce dossier n'existe pas."),
        _ => ex.Message,
    };

    private CancellationToken NewToken()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        return _cts.Token;
    }

    private void SetBusy(bool busy, string message, bool error = false)
    {
        _ready = !busy && _current.Length > 0;
        _list.IsEnabled = _create.IsEnabled = _choose.IsEnabled = _ready;
        _up.IsEnabled = _ready && ParentOf(_current) is not null;
        if (message.Length > 0 || !busy) _status.Text = message;
        // Pas de couleur nulle (elle donnerait du noir) : on enlève la couleur et le style « subtle » reprend.
        if (error) _status.Foreground = Brushes.IndianRed;
        else _status.ClearValue(TextBlock.ForegroundProperty);
        _status.Classes.Set("subtle", !error);
    }

    private static ListBoxItem FolderItem(FolderPick.Folder folder)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (Glyph("IconFolder") is { } icon)
            row.Children.Add(new PathIcon { Data = icon, Width = 14, Height = 14, Foreground = new SolidColorBrush(Color.Parse("#F2B84B")) });
        row.Children.Add(new TextBlock { Text = folder.Name, VerticalAlignment = VerticalAlignment.Center });
        // Caché ou système : plus pâle, comme dans les panneaux.
        return new ListBoxItem { Content = row, Tag = folder.Name, Opacity = folder.Hidden ? 0.55 : 1 };
    }

    private static Geometry? Glyph(string key) =>
        Application.Current?.TryGetResource(key, null, out var g) == true && g is Geometry geometry ? geometry : null;

    private static Button IconButton(string key, string tip)
    {
        var b = new Button { Padding = new Thickness(8, 4) };
        if (Glyph(key) is { } icon) b.Content = new PathIcon { Data = icon, Width = 14, Height = 14 };
        ToolTip.SetTip(b, tip);
        return b;
    }
}
