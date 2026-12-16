// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using TwinPanel.App.ViewModels;
using TwinPanel.Core.Terminal;

namespace TwinPanel.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        PanelView.AllowPassingOver(this);
        // « Quitter » : même chemin que la croix ou Alt+F4 (confirmation si des copies sont en cours).
        QuitButton.Click += (_, _) => Close();
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        CommandBox.AddHandler(KeyDownEvent, OnCommandBoxKeyDown, RoutingStrategies.Tunnel);
        FavoritesFlyout.Opening += (_, _) => BuildFavoritesMenu();
        ((MenuFlyout)ConnectionsButton.Flyout!).Opening += (_, _) => BuildConnectionsMenu();
        ((MenuFlyout)TerminalButton.Flyout!).Opening += (_, _) => BuildTerminalMenu();
        WireTerminalAddButton(AddLeftButton, right: false);
        WireTerminalAddButton(AddRightButton, right: true);
        LeftTabList.ContextRequested += OpenTerminalTabMenu;
        RightTabList.ContextRequested += OpenTerminalTabMenu;
        LeftTabList.DoubleTapped += RenameTerminalTab;
        RightTabList.DoubleTapped += RenameTerminalTab;
        RecentFlyout.Opening += (_, _) =>
        {
            if (Vm is { } vm) AppMenus.FillRecent(RecentFlyout.Items, vm);
        };
        // La liste refermée, le clavier revient aux fichiers.
        RecentFlyout.Closed += (_, _) => FocusActiveList();
        _tabSetsFlyout.Closed += (_, _) => FocusActiveList();

        Opened += async (_, _) =>
        {
            if (DataContext is not MainWindowViewModel vm) return;
            await vm.InitializeAsync();
            vm.StartAutoSync();
            MainWindowViewModel.CleanOldStaging();
            LeftPanel.FocusList();
            await vm.OfferFirstStartSyncAsync();
            await vm.OfferPendingTransfersAsync();
            await vm.OfferUpdateAsync(Environment.GetCommandLineArgs().Contains(TwinPanel.App.Services.UpdateService.FailedArgument));
        };
        Activated += (_, _) => Vm?.SetAppActive(true);
        Deactivated += (_, _) => Vm?.SetAppActive(false);
        Closing += async (_, e) =>
        {
            if (DataContext is not MainWindowViewModel vm) return;
            // Options → Comportement : on ne quitte pas sans prévenir au milieu d'une copie.
            if (!_closeConfirmed && vm.HasActiveJobs && vm.Settings.Behavior.ConfirmExitWithJobs)
            {
                e.Cancel = true;
                var dialogs = new TwinPanel.App.Services.DialogService(this);
                var kept = vm.HasKeptTransfers ? L.T("\nLes transferts avec un serveur pourront reprendre au prochain démarrage.") : string.Empty;
                if (await dialogs.ConfirmAsync(L.T("Quitter"), L.F("Des copies ou suppressions sont en cours : elles seront interrompues.{0}\nQuitter quand même ?", kept)))
                {
                    _closeConfirmed = true;
                    Close();
                }
                else Program.RestartAfterExit = false;
                return;
            }
            RememberTerminalHeight();
            vm.SaveSettings(Width, Height, WindowState == WindowState.Maximized);
            vm.Terminal.CloseAll();
        };
        ((MenuFlyout)StartMenuButton.Flyout!).Opening += (_, _) => BuildStartMenu();
        ((MenuFlyout)MainMenuButton.Flyout!).Opening += (_, _) =>
        {
            if (DataContext is MainWindowViewModel vm) AppMenus.BuildMain(((MenuFlyout)MainMenuButton.Flyout!).Items, vm, CopyPathsAsync);
        };
        DataContextChanged += (_, _) =>
        {
            if (Vm is not { } vm) return;
            vm.ShortcutsChanged += (_, _) => RebuildKeyBindings();
            vm.RestartRequested += (_, _) =>
            {
                Program.RestartAfterExit = true;
                Close();
            };
            vm.UpdateExitRequested += (_, restart) =>
            {
                Program.RestartAfterExit = restart;
                _closeConfirmed = true; // rien en cours : contrôlé avant l'installation
                Close();
            };
            vm.AppearanceChanged += (_, _) => ApplyAppearance();
            WireTerminal(vm);
            vm.HistoryMenuRequested += (_, _) => RecentFlyout.ShowAt(BackHost);
            vm.TabSetsMenuRequested += (_, _) =>
            {
                _tabSetsFlyout.Items.Clear();
                AppMenus.AddTabSets(_tabSetsFlyout.Items, vm);
                _tabSetsFlyout.ShowAt(MainMenuButton);
            };
            RebuildKeyBindings();
            ApplyAppearance();
        };
    }

    private MainWindowViewModel? Vm => DataContext as MainWindowViewModel;

    private MenuFlyout FavoritesFlyout => (MenuFlyout)FavoritesButton.Flyout!;
    private MenuFlyout RecentFlyout => (MenuFlyout)BackHost.ContextFlyout!;
    private readonly MenuFlyout _tabSetsFlyout = new() { Placement = PlacementMode.BottomEdgeAlignedLeft };

    /// <summary>Une liste refermée : le clavier revient aux fichiers.</summary>
    private void FocusActiveList()
    {
        if (Vm is { } vm) (vm.ActivePanel == vm.Left ? LeftPanel : RightPanel).FocusList();
    }

    /// <summary>Raccourcis en vigueur de la liste des dossiers récents.</summary>
    private List<KeyGesture> _historyGestures = [];

    /// <summary>Raccourcis en vigueur pour afficher / masquer le terminal : ils marchent aussi depuis le terminal.</summary>
    private List<KeyGesture> _terminalGestures = [];

    private void WireTerminal(MainWindowViewModel vm)
    {
        foreach (var screen in new[] { TerminalScreen, TerminalScreen2 })
        {
            bool right = screen == TerminalScreen2;
            screen.PassThrough = e => _terminalGestures.Any(g => g.Matches(e));
            screen.SearchRequested += () => vm.SearchTerminalCommand.Execute(null);
            screen.ConfirmPaste = text => new TwinPanel.App.Services.DialogService(this).ConfirmAsync(L.T("Coller dans le terminal"),
                L.F("Ce texte fait {0} lignes : le programme peut exécuter chacune dès le collage.\nColler quand même ?", text.Split('\n').Length));
            screen.FocusChanged += focused =>
            {
                vm.Terminal.HasFocus = TerminalScreen.IsFocused || TerminalScreen2.IsFocused;
                if (focused) vm.Terminal.ActivatePane(right);
            };
            screen.GridChanged += (columns, rows) =>
            {
                vm.Terminal.Columns = columns;
                vm.Terminal.Rows = rows;
            };
        }
        vm.Terminal.FocusFilesRequested += FocusActiveList;
        vm.Terminal.FocusTerminalRequested += () => Dispatcher.UIThread.Post(() =>
        {
            var screen = vm.Terminal.ActiveIsRight ? TerminalScreen2 : TerminalScreen;
            screen.ScrollToEnd();
            screen.Focus();
        }, DispatcherPriority.Loaded);
        vm.Terminal.CopyRequested += text => _ = Clipboard?.SetTextAsync(text);
        vm.ClipboardHost = new FileClipboardHost(this);
        vm.Terminal.PropertyChanging += (_, e) =>
        {
            if (e.PropertyName == nameof(TerminalPanelViewModel.IsOpen) && vm.Terminal.IsOpen) RememberTerminalHeight();
        };
        vm.Terminal.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(TerminalPanelViewModel.IsOpen)) LayOutTerminal(vm);
            // La largeur du second terminal n'existe qu'en côte à côte, sinon il garderait sa moitié.
            if (e.PropertyName == nameof(TerminalPanelViewModel.IsSplit))
            {
                LayOutTerminalSides(vm);
                PlaceTerminalStrips(vm);
            }
            if (e.PropertyName == nameof(TerminalPanelViewModel.Selected) && vm.Terminal.IsSearchOpen) RunTerminalSearch(vm, 0);
        };
        WireTerminalSearch(vm);
        TerminalSplitter.DragCompleted += (_, _) => RememberTerminalSplit(vm);
        vm.TerminalCommands.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(TerminalCommandsViewModel.IsOpen)) return;
            PlaceTerminalStrips(vm);
            LayOutCommands(vm);
        };
        CommandsSplitter.DragCompleted += (_, _) =>
        {
            if (TerminalArea.ColumnDefinitions[2].Width is { IsAbsolute: true } width) vm.Settings.Terminal.CommandsPanelWidth = width.Value;
        };
        // Fenêtre rétrécie ou agrandie : la largeur choisie, dans la place qu'il y a.
        TerminalArea.SizeChanged += (_, e) =>
        {
            if (e.WidthChanged) LayOutCommands(vm);
        };
        LayOutCommands(vm);
        PlaceTerminalStrips(vm);
    }

    /// <summary>La largeur du panneau des commandes n'existe que s'il est ouvert, sinon sa place resterait vide.</summary>
    private void LayOutCommands(MainWindowViewModel vm)
    {
        bool open = vm.TerminalCommands.IsOpen;
        var (terminal, commands) = (TerminalArea.ColumnDefinitions[0], TerminalArea.ColumnDefinitions[2]);
        terminal.MinWidth = open ? TerminalCommandsWidth.MinTerminal : 0;
        commands.MinWidth = open ? TerminalCommandsWidth.Min : 0;
        commands.Width = open
            ? new GridLength(TerminalCommandsWidth.ToApply(vm.Settings.Terminal.CommandsPanelWidth, TerminalArea.Bounds.Width - CommandsSplitter.Width))
            : GridLength.Auto;
    }

    private void LayOutTerminalSides(MainWindowViewModel vm)
    {
        double ratio = Math.Clamp(vm.Settings.Terminal.IntegratedSplitRatio, MinSplitRatio, 1 - MinSplitRatio);
        var (left, right) = (TerminalPanes.ColumnDefinitions[0], TerminalPanes.ColumnDefinitions[2]);
        left.Width = new GridLength(vm.Terminal.IsSplit ? ratio : 1, GridUnitType.Star);
        right.Width = vm.Terminal.IsSplit ? new GridLength(1 - ratio, GridUnitType.Star) : GridLength.Auto;
        right.MinWidth = vm.Terminal.IsSplit ? left.MinWidth : 0;
    }

    private const double MinSplitRatio = 0.15;

    private void RememberTerminalSplit(MainWindowViewModel vm)
    {
        double left = TerminalPanes.ColumnDefinitions[0].ActualWidth, right = TerminalPanes.ColumnDefinitions[2].ActualWidth;
        if (left + right > 0) vm.Settings.Terminal.IntegratedSplitRatio = left / (left + right);
    }

    private void WireTerminalSearch(MainWindowViewModel vm)
    {
        vm.Terminal.SearchRequested += () => Dispatcher.UIThread.Post(() =>
        {
            TerminalSearchBox.Focus();
            TerminalSearchBox.SelectAll();
            RunTerminalSearch(vm, 0);
        }, DispatcherPriority.Loaded);
        TerminalSearchBox.TextChanged += (_, _) => RunTerminalSearch(vm, 0);
        TerminalSearchOlder.Click += (_, _) => RunTerminalSearch(vm, -1);
        TerminalSearchNewer.Click += (_, _) => RunTerminalSearch(vm, 1);
        TerminalSearchClose.Click += (_, _) => CloseTerminalSearch(vm);
        TerminalSearchBox.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape) CloseTerminalSearch(vm);
            else if (e.Key == Key.Enter) RunTerminalSearch(vm, e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 1 : -1);
            else return;
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
    }

    private void RunTerminalSearch(MainWindowViewModel vm, int step)
    {
        var text = TerminalSearchBox.Text ?? string.Empty;
        var (position, count) = (vm.Terminal.ActiveIsRight ? TerminalScreen2 : TerminalScreen).Find(text, step);
        TerminalSearchResult.Text = text.Length == 0 ? string.Empty : count == 0 ? L.T("Aucun résultat") : $"{position} / {count}";
    }

    private void CloseTerminalSearch(MainWindowViewModel vm)
    {
        vm.Terminal.IsSearchOpen = false;
        TerminalScreen.ClearSearch();
        TerminalScreen2.ClearSearch();
        vm.Terminal.RequestFocus();
    }

    /// <summary>Les boutons du panneau sont posés en haut à droite : la dernière barre d'onglets leur laisse la place.</summary>
    private void PlaceTerminalStrips(MainWindowViewModel vm)
    {
        // Le panneau des commandes, quand il est ouvert, a déjà de la place au-dessus de lui.
        var last = vm.TerminalCommands.IsOpen ? new Thickness(4, 2) : new Thickness(4, 2, TerminalButtonsWidth, 2);
        LeftStrip.Margin = vm.Terminal.IsSplit ? new Thickness(4, 2) : last;
        RightStrip.Margin = last;
    }

    private const double TerminalButtonsWidth = 225;

    /// <summary>La hauteur du panneau est celle que l'utilisateur a choisie en tirant la séparation.</summary>
    private void RememberTerminalHeight()
    {
        if (Vm is { Terminal.IsOpen: true } vm)
            vm.Settings.Terminal.IntegratedHeight = TerminalPanelHeight.ToRemember(WorkArea.RowDefinitions[2].ActualHeight, vm.Settings.Terminal.IntegratedHeight);
    }

    private void LayOutTerminal(MainWindowViewModel vm)
    {
        var row = WorkArea.RowDefinitions[2];
        if (vm.Terminal.IsOpen)
        {
            row.MinHeight = MinTerminalHeight;
            row.Height = new GridLength(TerminalPanelHeight.ToApply(vm.Settings.Terminal.IntegratedHeight, WorkArea.Bounds.Height));
            WorkArea.RowDefinitions[0].MinHeight = MinFilesHeight;
        }
        else
        {
            row.MinHeight = 0;
            row.Height = GridLength.Auto;
            WorkArea.RowDefinitions[0].MinHeight = 0;
        }
    }

    private const double MinTerminalHeight = TerminalPanelHeight.MinTerminal;
    private const double MinFilesHeight = TerminalPanelHeight.MinFiles;

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (Vm is not { } vm) return;
        // Dans le terminal, ces touches sont celles du programme qui y tourne ; dans le panneau des commandes, celles du texte.
        if (e.Source is TerminalView || CommandsPane.IsKeyboardFocusWithin || TerminalSearchBar.IsKeyboardFocusWithin) return;

        // Ici et pas dans les raccourcis de la fenêtre : la liste garde les touches fléchées (Alt+Bas n'y arriverait pas).
        if (_historyGestures.Any(g => g.Matches(e)))
        {
            vm.ShowHistoryCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Tab)
        {
            // Dans une case de chemin (Ctrl+L), Tab complète le nom du dossier.
            if (e.KeyModifiers == KeyModifiers.None && PathField.Owns(e.Source)) return;
            if (e.KeyModifiers == KeyModifiers.None)
            {
                // Tab : passe à l'autre panneau.
                (vm.ActivePanel == vm.Left ? RightPanel : LeftPanel).FocusList();
                e.Handled = true;
            }
            else if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
            {
                // Ctrl+Tab / Ctrl+Maj+Tab : onglet suivant / précédent.
                vm.ActivePanel.NextTab(e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? -1 : 1);
                e.Handled = true;
            }
        }
        else if (e.Key == Key.D && e.KeyModifiers == KeyModifiers.Control)
        {
            FavoritesButton.Flyout?.ShowAt(FavoritesButton);
            e.Handled = true;
        }
        else if (e.Key == Key.L && e.KeyModifiers == KeyModifiers.Control)
        {
            vm.ActivePanel.BeginEditPathCommand.Execute(null);
            e.Handled = true;
        }
    }

    private async void OnCommandBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Vm is not { } vm) return;
        e.Handled = true;
        await vm.RunCommandLineAsync(keepOpen: e.KeyModifiers.HasFlag(KeyModifiers.Shift));
    }

    /// <summary>Le menu des favoris est reconstruit à chaque ouverture (liste modifiable).</summary>
    private void BuildFavoritesMenu()
    {
        if (Vm is not { } vm) return;
        var items = FavoritesFlyout.Items;
        items.Clear();

        items.Add(new MenuItem { Header = L.T("Ajouter le dossier actuel"), Command = vm.AddFavoriteCommand });

        if (vm.Favorites.Count == 0)
        {
            items.Add(new MenuItem { Header = L.T("(aucun favori)"), IsEnabled = false });
            return;
        }

        items.Add(new Separator());
        foreach (var fav in vm.Favorites)
        {
            var item = new MenuItem
            {
                Header = AppMenus.Literal(fav.Name),
                Command = vm.OpenFavoriteCommand,
                CommandParameter = fav,
            };
            ToolTip.SetTip(item, fav.Path);
            items.Add(item);
        }

        items.Add(new Separator());
        var remove = new MenuItem { Header = L.T("Retirer un favori") };
        foreach (var fav in vm.Favorites)
            remove.Items.Add(new MenuItem { Header = AppMenus.Literal(fav.Name), Command = vm.RemoveFavoriteCommand, CommandParameter = fav });
        items.Add(remove);
    }

    /// <summary>Bouton Terminal : reconstruit à chaque ouverture (serveurs et programmes installés peuvent changer).</summary>
    private void BuildTerminalMenu()
    {
        if (Vm is not { } vm) return;
        var items = ((MenuFlyout)TerminalButton.Flyout!).Items;
        items.Clear();
        items.Add(TerminalItem(vm, "ToggleTerminal", L.T("Afficher / masquer le terminal"), vm.ToggleTerminalPanelCommand));
        items.Add(TerminalItem(vm, "NewTerminal", L.T("Nouveau terminal ici"), vm.NewTerminalCommand));
        var duplicate = TerminalItem(vm, "DuplicateTerminal", L.T("Dupliquer ce terminal"), vm.DuplicateTerminalCommand);
        duplicate.IsEnabled = vm.Terminal.Selected?.Reopen is not null;
        items.Add(duplicate);
        var split = TerminalItem(vm, "ToggleTerminalSplit", L.T("Deux terminaux côte à côte"), vm.ToggleTerminalSplitCommand);
        split.ToggleType = MenuItemToggleType.CheckBox;
        split.IsChecked = vm.Terminal.IsSplit;
        items.Add(split);
        if (vm.Terminal.IsSplit) items.Add(TerminalItem(vm, "SwitchTerminalSide", L.T("Changer de côté"), vm.SwitchTerminalSideCommand));
        var search = TerminalItem(vm, "SearchTerminal", L.T("Chercher dans le terminal"), vm.SearchTerminalCommand);
        search.IsEnabled = vm.Terminal.Tabs.Count > 0;
        items.Add(search);
        items.Add(new Separator());
        AddTerminalPlaces(items, vm);
    }

    /// <summary>Bouton + d'un côté : ouvre ce qu'on y choisit, de ce côté.</summary>
    private void BuildTerminalAddMenu(Button button, bool right)
    {
        if (Vm is not { } vm) return;
        vm.Terminal.ActivatePane(right);
        var items = ((MenuFlyout)button.Flyout!).Items;
        items.Clear();
        items.Add(TerminalItem(vm, "NewTerminal", L.T("Nouveau terminal ici"), vm.NewTerminalCommand));
        items.Add(new Separator());
        AddTerminalPlaces(items, vm);

        // Le menu qui se ferme rend le clavier à l'autre côté : chaque choix redit le sien.
        foreach (var item in items.OfType<MenuItem>().Where(i => i.Command is not null))
        {
            var command = item.Command!;
            var parameter = item.CommandParameter;
            item.CommandParameter = null;
            item.Command = new CommunityToolkit.Mvvm.Input.RelayCommand(() =>
            {
                vm.Terminal.ActivatePane(right);
                command.Execute(parameter);
            });
        }
    }

    private void WireTerminalAddButton(Button button, bool right)
    {
        var flyout = (MenuFlyout)button.Flyout!;
        flyout.Opening += (_, _) => BuildTerminalAddMenu(button, right);
        flyout.Closed += (_, _) => ReturnToTerminalSide(right);
    }

    /// <summary>Un menu refermé rend le clavier à l'élément d'avant : on le remet dans le côté choisi.</summary>
    private void ReturnToTerminalSide(bool right) => Dispatcher.UIThread.Post(() =>
    {
        if (Vm is not { } vm || !vm.Terminal.IsOpen) return;
        if (right && !vm.Terminal.IsSplit) return;
        vm.Terminal.ActivatePane(right);
        vm.Terminal.RequestFocus();
    }, DispatcherPriority.Background);

    /// <summary>Double-clic sur un onglet du terminal, hors de ses boutons : le renommer.</summary>
    private void RenameTerminalTab(object? sender, TappedEventArgs e)
    {
        if (Vm is not { } vm || e.Source is not Control { DataContext: TerminalTabViewModel tab } source) return;
        if (source.FindAncestorOfType<Button>(includeSelf: true) is not null) return;
        e.Handled = true;
        _ = vm.RenameTerminalAsync(tab);
    }

    private ContextMenu? _terminalTabMenu;

    /// <summary>Clic droit sur un onglet du terminal : en côte à côte, on choisit le côté de la copie.</summary>
    private void OpenTerminalTabMenu(object? sender, ContextRequestedEventArgs e)
    {
        if (Vm is not { } vm || e.Source is not Control { DataContext: TerminalTabViewModel tab } source) return;
        e.Handled = true;
        bool? chosen = null;
        var menu = new ContextMenu();
        menu.Items.Add(new MenuItem
        {
            Header = tab.ServerId is null ? L.T("Relancer") : L.T("Reconnecter"),
            IsEnabled = tab.Restart is not null && (tab.Session is not null || tab.IsPinned),
            Command = new CommunityToolkit.Mvvm.Input.AsyncRelayCommand(() =>
            {
                chosen = vm.Terminal.RightTabs.Contains(tab);
                return vm.ReconnectTerminal(tab);
            }),
        });
        menu.Items.Add(new Separator());
        menu.Items.Add(new MenuItem { Header = L.T("Renommer…"), Command = new CommunityToolkit.Mvvm.Input.AsyncRelayCommand(() => vm.RenameTerminalAsync(tab)) });
        menu.Items.Add(new MenuItem
        {
            Header = tab.IsPinned ? L.T("Détacher cet onglet") : L.T("Épingler cet onglet"),
            Command = new CommunityToolkit.Mvvm.Input.RelayCommand(() =>
            {
                chosen = vm.Terminal.RightTabs.Contains(tab);
                vm.Terminal.SetPinned(tab, !tab.IsPinned);
            }),
        });
        menu.Items.Add(new Separator());

        void AddChoice(string header, bool right) => menu.Items.Add(new MenuItem
        {
            Header = header,
            IsEnabled = tab.Reopen is not null,
            Command = new CommunityToolkit.Mvvm.Input.AsyncRelayCommand(() =>
            {
                chosen = right;
                return vm.DuplicateTerminalTo(tab, right);
            }),
        });

        if (vm.Terminal.IsSplit)
        {
            AddChoice(L.T("Dupliquer à gauche"), right: false);
            AddChoice(L.T("Dupliquer à droite"), right: true);
            menu.Items.Add(new Separator());
            bool isRight = vm.Terminal.RightTabs.Contains(tab);
            menu.Items.Add(new MenuItem
            {
                Header = isRight ? L.T("Déplacer à gauche") : L.T("Déplacer à droite"),
                IsEnabled = (isRight ? vm.Terminal.RightTabs : vm.Terminal.LeftTabs).Count > 1,
                Command = new CommunityToolkit.Mvvm.Input.RelayCommand(() =>
                {
                    chosen = !isRight;
                    vm.Terminal.MoveTab(tab);
                }),
            });
        }
        else
        {
            AddChoice(L.T("Dupliquer"), right: false);
        }

        menu.Closed += (_, _) =>
        {
            if (chosen is { } right) ReturnToTerminalSide(right);
        };
        _terminalTabMenu = menu;
        menu.Open(source);
    }

    private static void AddTerminalPlaces(ItemCollection items, MainWindowViewModel vm)
    {
        items.Add(new MenuItem { Header = L.T("Sur ce PC"), IsEnabled = false });
        foreach (var shell in OptionsViewModel.IntegratedShells)
        {
            if (shell.Value == TwinPanel.Core.Settings.TerminalShell.Custom && string.IsNullOrWhiteSpace(vm.Settings.Terminal.IntegratedShellPath)) continue;
            items.Add(new MenuItem { Header = shell.Label, Command = vm.NewShellTerminalCommand, CommandParameter = shell.Value });
        }

        items.Add(new Separator());
        items.Add(new MenuItem { Header = L.T("Sur un serveur"), IsEnabled = false });
        var servers = vm.TerminalServers;
        if (servers.Count == 0) items.Add(new MenuItem { Header = L.T("(aucun serveur SFTP / SCP enregistré)"), IsEnabled = false });
        foreach (var profile in servers)
        {
            var header = vm.IsServerConnected(profile) ? L.F("{0}  ● connecté", profile.Name) : profile.Name;
            items.Add(new MenuItem { Header = AppMenus.Literal(header), Command = vm.NewServerTerminalCommand, CommandParameter = profile });
        }
    }

    private static MenuItem TerminalItem(MainWindowViewModel vm, string id, string header, System.Windows.Input.ICommand command)
    {
        var item = new MenuItem { Header = header, Command = command };
        if (TwinPanel.App.Services.CommandCatalog.Find(id) is { } info && AppMenus.Gesture(TwinPanel.App.Services.CommandCatalog.GesturesFor(info, vm.Settings.Shortcuts)) is { } gesture)
            item.InputGesture = gesture;
        return item;
    }

    /// <summary>Menu des connexions : gestionnaire, connexion rapide, connexions ouvertes, connexions enregistrées.</summary>
    private void BuildConnectionsMenu()
    {
        if (Vm is not { } vm) return;
        var items = ((MenuFlyout)ConnectionsButton.Flyout!).Items;
        items.Clear();
        items.Add(new MenuItem { Header = L.T("Gestionnaire de connexions…"), InputGesture = new KeyGesture(Key.F, KeyModifiers.Control), Command = vm.OpenConnectionManagerCommand });
        items.Add(new MenuItem { Header = L.T("Connexion rapide…"), InputGesture = new KeyGesture(Key.N, KeyModifiers.Control), Command = vm.QuickConnectCommand });

        var open = vm.RemoteSessions?.Sessions ?? [];
        if (open.Count > 0)
        {
            items.Add(new Separator());
            items.Add(new MenuItem { Header = L.T("Connexions ouvertes"), IsEnabled = false });
            foreach (var s in open)
            {
                var item = new MenuItem { Header = AppMenus.Literal($"{s.Profile.Name}  ({s.Scheme}://{s.Alias})") };
                item.Items.Add(new MenuItem { Header = L.T("Afficher dans le panneau actif"), Command = vm.ShowSessionCommand, CommandParameter = s });
                item.Items.Add(new MenuItem { Header = L.T("Déconnecter"), Command = vm.DisconnectCommand, CommandParameter = s });
                items.Add(item);
            }
            items.Add(new MenuItem { Header = L.T("Déconnecter le panneau actif"), InputGesture = new KeyGesture(Key.F, KeyModifiers.Control | KeyModifiers.Shift), Command = vm.DisconnectCommand });
            items.Add(new MenuItem { Header = L.T("Propriétés / droits…"), Command = vm.ShowPropertiesCommand, InputGesture = new Avalonia.Input.KeyGesture(Avalonia.Input.Key.Enter, Avalonia.Input.KeyModifiers.Alt) });
        }

        var saved = vm.Connections?.Profiles ?? [];
        if (saved.Count > 0)
        {
            items.Add(new Separator());
            // Les plus récemment utilisées d'abord (15 au maximum ; toutes sont dans le gestionnaire).
            foreach (var p in saved.OrderByDescending(p => p.LastUsedUtc ?? DateTime.MinValue).ThenBy(p => p.Name).Take(15))
            {
                var item = new MenuItem { Header = AppMenus.Literal($"{p.Name}  —  {p.Summary}"), Command = vm.ConnectProfileCommand, CommandParameter = p };
                ToolTip.SetTip(item, TwinPanel.Core.Remote.RemoteProtocols.Label(p.Protocol) + (p.Group.Length > 0 ? $" — {p.Group}" : string.Empty));
                items.Add(item);
            }
        }
    }

    /// <summary>Les seuls raccourcis actifs quand le clavier est dans le terminal.</summary>
    private static readonly HashSet<string> TerminalShortcuts =
        ["ToggleTerminal", "NewTerminal", "DuplicateTerminal", "ToggleTerminalSplit", "SwitchTerminalSide", "SearchTerminal"];

    private bool TerminalHasKeyboard => TerminalScreen.IsFocused || TerminalScreen2.IsFocused
        || CommandsPane.IsKeyboardFocusWithin || TerminalSearchBar.IsKeyboardFocusWithin;

    /// <summary>Couper / Copier / Coller des fichiers : pas quand on tape du texte (chemin, nom, ligne de commande…), qui garde les siens.</summary>
    // Ctrl+Z (annuler la dernière opération) aussi : dans une case de texte, il annule la frappe.
    private static readonly HashSet<string> FileClipboardCommands = ["ClipboardCopy", "ClipboardCut", "ClipboardPaste", "UndoRename"];

    private bool TextHasKeyboard => FocusManager?.GetFocusedElement() is TextBox;

    /// <summary>
    /// Les raccourcis de la fenêtre passent avant la zone qui a le clavier. Sans ce garde, F8 ou Ctrl+W tapés
    /// dans un programme du terminal agiraient sur les fichiers. Refusé, le raccourci laisse la touche continuer.
    /// </summary>
    private sealed class FilesShortcut(System.Windows.Input.ICommand command, Func<bool> allowed) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add => command.CanExecuteChanged += value;
            remove => command.CanExecuteChanged -= value;
        }

        public bool CanExecute(object? parameter) => allowed() && command.CanExecute(parameter);
        public void Execute(object? parameter) => command.Execute(parameter);
    }

    private bool _closeConfirmed;

    /// <summary>Raccourcis clavier : ceux du catalogue, ou ceux choisis dans Options → Raccourcis.</summary>
    private void RebuildKeyBindings()
    {
        if (Vm is not { } vm) return;
        HangWatchdog.Step("Raccourcis : reconstruction");
        KeyBindings.Clear();
        _historyGestures = [];
        _terminalGestures = [];
        foreach (var info in TwinPanel.App.Services.CommandCatalog.All)
        {
            var command = TwinPanel.App.Services.CommandCatalog.Resolve(vm, info, L.F("touche {0}", TwinPanel.App.Services.CommandCatalog.GesturesFor(info, vm.Settings.Shortcuts)));
            if (command is null) continue;
            if (info.Id == "ShowHistory")
            {
                foreach (var part in TwinPanel.App.Services.CommandCatalog.GesturesFor(info, vm.Settings.Shortcuts).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    if (AppMenus.Gesture(part) is { } gesture) _historyGestures.Add(gesture);
                continue;
            }
            foreach (var text in TwinPanel.App.Services.CommandCatalog.GesturesFor(info, vm.Settings.Shortcuts)
                         .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                try
                {
                    var gesture = KeyGesture.Parse(text);
                    bool forTerminal = TerminalShortcuts.Contains(info.Id);
                    bool clipboard = FileClipboardCommands.Contains(info.Id);
                    KeyBindings.Add(new KeyBinding
                    {
                        Gesture = gesture,
                        Command = forTerminal ? command
                            : clipboard ? new FilesShortcut(command, () => !TerminalHasKeyboard && !TextHasKeyboard)
                            : new FilesShortcut(command, () => !TerminalHasKeyboard),
                        CommandParameter = info.Parameter!,
                    });
                    if (forTerminal) _terminalGestures.Add(gesture);
                }
                catch (Exception ex) when (ex is ArgumentException or FormatException or KeyNotFoundException)
                {
                    vm.StatusMessage = $"Raccourci ignoré (illisible) pour « {info.Label} » : {text}";
                }
            }
        }
    }

    /// <summary>Options → Affichage : police, taille, lignes et colonnes.</summary>
    private void ApplyAppearance()
    {
        if (Vm is not { } vm) return;
        var a = vm.Settings.Appearance;
        var size = Math.Clamp(a.FontSize, 9, 28);
        HangWatchdog.Step($"Apparence : police « {a.FontFamily} » {size}");
        // Pour TOUTES les fenêtres (Options, connexions, questions…) :
        // - AppFontSize / AppFontFamily : texte des fenêtres (style « :is(Window) » dans App.axaml) ;
        // - ControlContentThemeFontSize : boutons, listes, onglets, cases du thème Fluent ;
        // - PanelFontSize : cellules des listes de fichiers.
        if (Avalonia.Application.Current is { } app)
        {
            app.Resources["AppFontSize"] = size;
            app.Resources["ControlContentThemeFontSize"] = size;
            app.Resources["PanelFontSize"] = MainWindowViewModel.PanelFontSize(a);
            // Titres des onglets (rubriques des Options, onglets du gestionnaire de connexions…), un peu plus grands que le texte.
            app.Resources["TabItemHeaderFontSize"] = size + 2;
            app.Resources["FileIconSize"] = TwinPanel.Core.Settings.UiSizes.IconSize(a.FileIconSize);
            app.Resources["AppFontFamily"] = string.IsNullOrWhiteSpace(a.FontFamily)
                ? new Avalonia.Media.FontFamily("fonts:Inter#Inter")
                : new Avalonia.Media.FontFamily(a.FontFamily);
        }
        // Taille de toute l'interface (toutes les fenêtres, menus et infobulles), appliquée tout de suite.
        Services.UiScaling.Set(TwinPanel.Core.Settings.UiSizes.Scale(a.UiScale) / 100.0);
        LeftPanel.ApplyAppearance(a);
        RightPanel.ApplyAppearance(a);
        HangWatchdog.Step("Apparence : appliquée");
    }

    /// <summary>Menu Démarrer personnel, reconstruit à chaque ouverture (les sous-menus viennent du champ « Sous-menu »).</summary>
    /// <summary>Noms (ou chemins complets) des éléments marqués dans le presse-papiers.</summary>
    private async Task CopyPathsAsync(bool namesOnly)
    {
        if (DataContext is MainWindowViewModel vm && Clipboard is { } clipboard)
            await clipboard.SetTextAsync(vm.GetPathsForClipboard(namesOnly));
    }

    private void BuildStartMenu()
    {
        if (Vm is not { } vm) return;
        var items = ((MenuFlyout)StartMenuButton.Flyout!).Items;
        items.Clear();
        var groups = new Dictionary<string, MenuItem>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var c in vm.StartMenu)
        {
            var target = items;
            if (c.Group.Length > 0)
            {
                if (!groups.TryGetValue(c.Group, out var parent))
                {
                    parent = new MenuItem { Header = AppMenus.Literal(c.Group) };
                    groups[c.Group] = parent;
                    items.Add(parent);
                }
                target = parent.Items;
            }
            if (c.Kind == TwinPanel.Core.Settings.CustomCommandKind.Separator) { target.Add(new Separator()); continue; }
            var item = new MenuItem
            {
                Header = AppMenus.Literal(c.Label.Length > 0 ? c.Label : c.Target),
                Command = vm.RunCustomCommandCommand,
                CommandParameter = c,
                Icon = CustomIcons.For(c) is { } g ? new PathIcon { Data = g, Width = 14, Height = 14 } : null,
            };
            if (c.Tooltip.Length > 0) ToolTip.SetTip(item, c.Tooltip);
            target.Add(item);
        }
        if (vm.StartMenu.Count == 0) items.Add(new MenuItem { Header = L.T("(menu vide)"), IsEnabled = false });
        items.Add(new Separator());
        items.Add(new MenuItem { Header = L.T("Modifier ce menu…"), Command = vm.OpenOptionsCommand, CommandParameter = "StartMenu" });
    }
}
