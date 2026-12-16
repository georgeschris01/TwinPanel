// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using TwinPanel.App.Services;
using TwinPanel.Core.Diagnostics;

namespace TwinPanel.App.Views;

/// <summary>
/// Fenêtre « Journal de fonctionnement » (≡ → Aide) : les lignes des 60 derniers jours, la plus récente en haut,
/// des cases pour choisir ce qu'on voit, le mode dépannage et « Signaler un bug… ». Elle suit les nouvelles lignes en direct.
/// </summary>
public sealed class AppLogWindow : Window
{
    private sealed record Row(LogEntry Entry, string Time, string Category);

    private static readonly (string Label, int Days)[] Periods =
    [
        (L.T("Aujourd'hui"), 0), (L.T("7 derniers jours"), 7), (L.T("30 derniers jours"), 30), (L.T("60 derniers jours (tout)"), 60),
    ];

    public static string CategoryLabel(LogCategory c) => c switch
    {
        LogCategory.Program => L.T("Programme"),
        LogCategory.Connection => L.T("Connexions"),
        LogCategory.Update => L.T("Mises à jour"),
        LogCategory.AutoSync => L.T("Synchro automatique"),
        _ => L.T("Opérations"),
    };

    private readonly TextBox _search = new() { PlaceholderText = L.T("Rechercher dans le journal…"), MinWidth = 280 };
    private readonly ComboBox _period = new() { MinWidth = 170 };
    private readonly Dictionary<LogCategory, CheckBox> _categories = [];
    private readonly CheckBox _detail = new() { Content = L.T("Détail technique") };
    private readonly CheckBox _errorsOnly = new() { Content = L.T("Erreurs seulement") };
    private readonly CheckBox _troubleshoot = new() { Content = L.T("Mode dépannage : noter aussi le détail technique (jusqu'à la fermeture de TwinPanel)") };
    private readonly ListBox _list = new();
    private readonly TextBox _details = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 110 };
    private readonly TextBlock _count = new() { Classes = { "subtle" }, VerticalAlignment = VerticalAlignment.Center };
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly List<LogEntry> _all = [];
    private readonly List<LogEntry> _incoming = [];
    private List<Row> _rows = [];

    public AppLogWindow()
    {
        Title = L.T("Journal de fonctionnement");
        Width = 1050;
        Height = 680;
        MinWidth = 700;
        MinHeight = 440;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Bind(BackgroundProperty, this.GetResourceObservable("AppBackground"));

        _period.ItemsSource = Periods.Select(p => p.Label).ToArray();
        _period.SelectedIndex = 1;
        _search.TextChanged += (_, _) => Fill();
        _period.SelectionChanged += (_, _) => Fill();

        var filters = new WrapPanel { Orientation = Orientation.Horizontal };
        filters.Children.Add(new TextBlock { Text = L.T("Afficher :"), Classes = { "subtle" }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
        foreach (var c in Enum.GetValues<LogCategory>())
        {
            var box = new CheckBox { Content = CategoryLabel(c), IsChecked = true, Margin = new Thickness(0, 0, 14, 0) };
            box.IsCheckedChanged += (_, _) => Fill();
            _categories[c] = box;
            filters.Children.Add(box);
        }
        _detail.Margin = new Thickness(0, 0, 14, 0);
        _detail.IsCheckedChanged += (_, _) => Fill();
        _errorsOnly.IsCheckedChanged += (_, _) => Fill();
        filters.Children.Add(_detail);
        filters.Children.Add(_errorsOnly);

        var top = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        top.Children.Add(_search);
        top.Children.Add(_period);
        top.Children.Add(_count);

        _list.ItemTemplate = new FuncDataTemplate<Row>((row, _) => RowView(row));
        _list.SelectionChanged += (_, _) => ShowSelected();

        _troubleshoot.IsChecked = AppLog.DetailEnabled;
        _troubleshoot.IsCheckedChanged += (_, _) =>
        {
            bool on = _troubleshoot.IsChecked == true;
            if (on == AppLog.DetailEnabled) return;
            AppLog.DetailEnabled = on;
            AppLog.Info(LogCategory.Program, on ? L.T("Mode dépannage activé") : L.T("Mode dépannage arrêté"));
            if (on)
            {
                BugReportContext.LogSnapshot(this);
                _detail.IsChecked = true;
            }
        };

        var openFolder = new Button { Content = L.T("Ouvrir le dossier") };
        openFolder.Click += (_, _) => OpenFolder();
        var copy = new Button { Content = L.T("Copier les lignes affichées") };
        copy.Click += async (_, _) =>
        {
            if (Clipboard is { } c) await c.SetTextAsync(string.Join(Environment.NewLine, Visible().Select(AppLogFile.Format)));
        };
        var report = new Button { Content = L.T("Signaler un bug…"), Classes = { "accent" } };
        report.Click += async (_, _) => await ReportBugAsync();
        var close = new Button { Content = L.T("Fermer"), MinWidth = 90, IsCancel = true };
        close.Click += (_, _) => Close();

        var buttons = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        var left = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        left.Children.Add(report);
        left.Children.Add(copy);
        left.Children.Add(openFolder);
        buttons.Children.Add(left);
        Grid.SetColumn(close, 2);
        buttons.Children.Add(close);

        var header = new Grid { ColumnDefinitions = Columns(), Margin = new Thickness(10, 0, 10, 0) };
        AddCell(header, L.T("Date"), 0, Header);
        AddCell(header, L.T("Partie"), 1, Header);
        AddCell(header, L.T("Ce qui s'est passé"), 2, Header);

        var note = new TextBlock
        {
            Text = L.F("Gardé {0} jours, {1} au plus. Aucun chemin, nom de fichier, nom de serveur, identifiant ni mot de passe n'y est écrit : un rapport peut être envoyé tel quel.",
                AppLogFile.KeepDays, TwinPanel.Core.FileEntry.FormatSize(AppLogFile.MaxBytes)),
            Classes = { "subtle" }, TextWrapping = TextWrapping.Wrap,
        };

        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*,Auto,Auto,Auto,Auto"), Margin = new Thickness(16) };
        void Put(Control c, int row, double top = 0)
        {
            c.Margin = new Thickness(0, top, 0, 0);
            Grid.SetRow(c, row);
            root.Children.Add(c);
        }
        Put(top, 0);
        Put(filters, 1, 8);
        Put(header, 2, 10);
        Put(_list, 3, 4);
        Put(_details, 4, 10);
        Put(_troubleshoot, 5, 8);
        Put(note, 6, 4);
        Put(buttons, 7, 10);
        Content = root;

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { e.Handled = true; Close(); }
            else if (e.Key == Key.F && e.KeyModifiers == KeyModifiers.Control) { e.Handled = true; _search.Focus(); }
        };
        _refresh.Tick += (_, _) => FlushIncoming();
        if (AppLog.Current is { } log) log.Written += OnWritten;
        Closed += (_, _) =>
        {
            if (AppLog.Current is { } l) l.Written -= OnWritten;
            _refresh.Stop();
        };
        Opened += async (_, _) =>
        {
            _search.Focus();
            var all = AppLog.Current is { } log ? await Task.Run(log.ReadAll) : [];
            lock (_incoming) _incoming.Clear(); // déjà dans le fichier relu
            _all.AddRange(all);
            Fill();
            _refresh.Start();
        };
        ShowSelected();
    }

    private static ColumnDefinitions Columns() => new("150,150,*");

    private const int Header = 1, Problem = 2, Faint = 3;

    private static void AddCell(Grid grid, string text, int column, int style = 0)
    {
        var cell = new TextBlock
        {
            Text = text,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0),
        };
        if (style == Header) { cell.FontWeight = FontWeight.SemiBold; cell.Classes.Add("subtle"); }
        if (style == Problem) { cell.Foreground = Brushes.IndianRed; cell.FontWeight = FontWeight.SemiBold; }
        if (style == Faint) cell.Classes.Add("subtle");
        Grid.SetColumn(cell, column);
        grid.Children.Add(cell);
    }

    private static Control RowView(Row? row)
    {
        var grid = new Grid { ColumnDefinitions = Columns() };
        if (row is null) return grid;
        int style = row.Entry.IsError ? Problem : row.Entry.Level == LogLevel.Detail ? Faint : 0;
        AddCell(grid, row.Time, 0, style == Problem ? Problem : 0);
        AddCell(grid, row.Category, 1, style == Problem ? Problem : 0);
        AddCell(grid, row.Entry.Message, 2, style);
        return grid;
    }

    private void OnWritten(LogEntry e)
    {
        lock (_incoming) _incoming.Add(e);
    }

    /// <summary>Nouvelles lignes ajoutées par paquets (le mode dépannage peut en écrire beaucoup).</summary>
    private void FlushIncoming()
    {
        List<LogEntry> batch;
        lock (_incoming)
        {
            if (_incoming.Count == 0) return;
            batch = [.. _incoming];
            _incoming.Clear();
        }
        _all.AddRange(batch);
        Fill();
    }

    private IEnumerable<LogEntry> Visible()
    {
        int days = Periods[Math.Max(0, _period.SelectedIndex)].Days;
        var since = days == 0 ? DateTime.Today : DateTime.Now.AddDays(-days);
        var query = _search.Text?.Trim();
        return _all.Where(e => e.Time >= since
                               && _categories[e.Category].IsChecked == true
                               && (e.Level != LogLevel.Detail || _detail.IsChecked == true)
                               && (_errorsOnly.IsChecked != true || e.IsError)
                               && (string.IsNullOrEmpty(query) || e.Message.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                                   || CategoryLabel(e.Category).Contains(query, StringComparison.CurrentCultureIgnoreCase)));
    }

    private void Fill()
    {
        var selected = (_list.SelectedItem as Row)?.Entry;
        _rows = Visible().Reverse().Take(5000)
            .Select(e => new Row(e, e.Time.ToString("g", CultureInfo.CurrentCulture) + e.Time.ToString(":ss", CultureInfo.InvariantCulture), CategoryLabel(e.Category)))
            .ToList();
        _list.ItemsSource = _rows;
        int errors = _rows.Count(r => r.Entry.IsError);
        _count.Text = L.F("{0} ligne(s), dont {1} erreur(s)", _rows.Count, errors);
        if (selected is not null && _rows.FirstOrDefault(r => r.Entry == selected) is { } again) _list.SelectedItem = again;
        ShowSelected();
    }

    private void ShowSelected() =>
        _details.Text = _list.SelectedItem is Row row
            ? $"{row.Entry.Time.ToString("G", CultureInfo.CurrentCulture)} — {row.Category}{(row.Entry.IsError ? " — " + L.T("erreur") : string.Empty)}{Environment.NewLine}{row.Entry.Message.Replace(" ⏎ ", Environment.NewLine)}"
            : L.T("Choisis une ligne pour la voir en entier.");

    private void OpenFolder()
    {
        if (AppLog.Current is not { } log) return;
        try
        {
            Directory.CreateDirectory(log.Directory);
            ShellService.Open(log.Directory);
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException) { }
    }

    /// <summary>
    /// Copie le rapport (version, système, lignes affichées ; sinon les 30 dernières minutes) et ouvre la page « Nouvelle Issue » de GitHub.
    /// Rien n'est envoyé par TwinPanel.
    /// </summary>
    private async Task ReportBugAsync()
    {
        var dialogs = new DialogService(this);
        var lines = Visible().ToList();
        if (lines.Count == 0) lines = _all.Where(e => e.Time >= DateTime.Now.AddMinutes(-30)).ToList();
        var info = BugReportContext.Build(this);
        var url = BugReport.NewIssueUrl(info, lines, out var complete);
        if (!await dialogs.ConfirmAsync(L.T("Signaler un bug"),
                L.F("TwinPanel va ouvrir la page « New issue » de GitHub avec une fiche de bug déjà préparée : l'environnement (version, système, installation…), les réglages modifiés et {0} ligne(s) du journal. Elle est aussi copiée dans le presse-papiers.{1}{1}Sur cette page : complète le résumé, les étapes pour reproduire, le résultat obtenu et le résultat attendu, coche la fréquence, relis la fiche, puis clique sur « Create ». Il faut un compte GitHub (gratuit), et une Issue est visible par tous.{1}{1}Rien n'est envoyé sans toi : tu vois tout ce que tu envoies.",
                    Math.Min(lines.Count, BugReport.MaxLines), Environment.NewLine)
                + (complete ? string.Empty : Environment.NewLine + Environment.NewLine + L.T("La fiche est trop longue pour l'adresse de GitHub : seules les dernières lignes du journal seront dans la page. Pour envoyer la fiche complète, remplace tout le texte de la page en collant avec Ctrl+V, avant de la remplir."))))
            return;
        if (Clipboard is { } c) await c.SetTextAsync(BugReport.Build(info, lines));
        AppLog.Info(LogCategory.Program, L.T("Rapport de bug copié, page GitHub ouverte"));
        try { ShellService.Open(url); }
        catch (Exception ex) when (ex is Win32Exception or FileNotFoundException)
        {
            await dialogs.ShowErrorAsync(L.T("Signaler un bug"), L.F("Le navigateur ne s'est pas ouvert. Le rapport est copié : va sur {0}", "https://github.com/" + TwinPanel.Core.About.DownloadCount.Repository + "/issues"));
        }
    }
}
