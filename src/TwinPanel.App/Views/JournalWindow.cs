// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using TwinPanel.Core.Journal;

namespace TwinPanel.App.Views;

/// <summary>
/// Fenêtre « Journal des opérations » (Ctrl+J) : les opérations des 90 derniers jours, la plus récente en haut,
/// avec recherche, filtres, détail complet, « Aller à l'emplacement » et « Annuler cette opération ».
/// Elle se met à jour toute seule quand une opération commence ou se termine.
/// </summary>
public sealed class JournalWindow : Window
{
    /// <summary>Une ligne de la liste (textes préparés une fois).</summary>
    private sealed record Row(JournalEntry Entry, string Time, string Summary, string Place, string Result, bool Problem);

    private static readonly (string Label, int Days)[] Periods =
    [
        (L.T("Aujourd'hui"), 0), (L.T("7 derniers jours"), 7), (L.T("30 derniers jours"), 30), (L.T("90 derniers jours (tout)"), 90),
    ];

    private readonly OperationJournal _journal;
    private readonly Func<JournalEntry, Task<bool>> _undo;
    private readonly Func<JournalEntry, Task> _goTo;
    private readonly TextBox _search = new() { PlaceholderText = L.T("Rechercher (nom, dossier, connexion)…"), MinWidth = 320 };
    private readonly ComboBox _category = new() { MinWidth = 200 };
    private readonly ComboBox _period = new() { MinWidth = 170 };
    private readonly ListBox _list = new();
    private readonly TextBox _details = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 170 };
    private readonly TextBlock _count = new() { Classes = { "subtle" }, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _undoButton, _goToButton, _copyButton;
    private IReadOnlyList<JournalEntry> _all = [];
    private Dictionary<Guid, JournalEntry> _byId = [];
    private bool _busy;

    public JournalWindow(OperationJournal journal, Func<JournalEntry, Task<bool>> undo, Func<JournalEntry, Task> goTo)
    {
        _journal = journal;
        _undo = undo;
        _goTo = goTo;
        Title = L.T("Journal des opérations");
        Width = 1000;
        Height = 660;
        MinWidth = 640;
        MinHeight = 420;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Bind(BackgroundProperty, this.GetResourceObservable("AppBackground"));

        _category.ItemsSource = new[]
        {
            L.T("Toutes les opérations"), L.T("Copies et déplacements"), L.T("Renommages"), L.T("Suppressions"), L.T("Créations"), L.T("Annulations"),
        };
        _category.SelectedIndex = 0;
        _period.ItemsSource = Periods.Select(p => p.Label).ToArray();
        _period.SelectedIndex = Periods.Length - 1;
        _search.TextChanged += (_, _) => Fill();
        _category.SelectionChanged += (_, _) => Fill();
        _period.SelectionChanged += (_, _) => Fill();

        _list.ItemTemplate = new FuncDataTemplate<Row>((row, _) => RowView(row));
        _list.SelectionChanged += (_, _) => ShowSelected();
        _list.DoubleTapped += async (_, e) =>
        {
            if (Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<ListBoxItem>(e.Source as Visual, includeSelf: true) is not null)
                await GoToAsync();
        };

        _goToButton = new Button { Content = L.T("Aller à l'emplacement"), MinWidth = 120 };
        _goToButton.Click += async (_, _) => await GoToAsync();
        _undoButton = new Button { Content = L.T("Annuler cette opération…"), MinWidth = 120 };
        _undoButton.Click += async (_, _) => await UndoAsync();
        _copyButton = new Button { Content = L.T("Copier les détails"), MinWidth = 120 };
        _copyButton.Click += async (_, _) => { if (Clipboard is { } c && _details.Text is { Length: > 0 } text) await c.SetTextAsync(text); };
        var close = new Button { Content = L.T("Fermer"), MinWidth = 90, IsCancel = true };
        close.Click += (_, _) => Close();

        var filters = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        filters.Children.Add(_search);
        filters.Children.Add(_category);
        filters.Children.Add(_period);
        filters.Children.Add(_count);

        var header = new Grid { ColumnDefinitions = Columns(), Margin = new Thickness(10, 0, 10, 0) };
        AddCell(header, L.T("Date"), 0, header: true);
        AddCell(header, L.T("Opération"), 1, header: true);
        AddCell(header, L.T("Emplacement"), 2, header: true);
        AddCell(header, L.T("Résultat"), 3, header: true);

        var buttons = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        var left = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        left.Children.Add(_goToButton);
        left.Children.Add(_undoButton);
        left.Children.Add(_copyButton);
        buttons.Children.Add(left);
        Grid.SetColumn(close, 2);
        buttons.Children.Add(close);

        var note = new TextBlock
        {
            Text = L.T("Gardé 90 jours. Ctrl+Z annule la dernière opération qui peut l'être (déplacement, renommage, création)."),
            Classes = { "subtle" }, TextWrapping = TextWrapping.Wrap,
        };

        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto,Auto,Auto"), Margin = new Thickness(16) };
        void Put(Control c, int row, double top = 0)
        {
            c.Margin = new Thickness(0, top, 0, 0);
            Grid.SetRow(c, row);
            root.Children.Add(c);
        }
        Put(filters, 0);
        Put(header, 1, 10);
        Put(_list, 2, 4);
        Put(_details, 3, 10);
        Put(note, 4, 6);
        Put(buttons, 5, 10);
        Content = root;

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { e.Handled = true; Close(); }
            else if (e.Key == Key.F && e.KeyModifiers == KeyModifiers.Control) { e.Handled = true; _search.Focus(); }
        };
        _journal.Changed += OnJournalChanged;
        Closed += (_, _) => _journal.Changed -= OnJournalChanged;
        Opened += async (_, _) =>
        {
            _search.Focus();
            await ReloadAsync();
        };
        ShowSelected();
    }

    private static ColumnDefinitions Columns() => new("130,*,170,110");

    private static void AddCell(Grid grid, string text, int column, bool header = false, bool problem = false)
    {
        var cell = new TextBlock
        {
            Text = text,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0),
        };
        if (header) { cell.FontWeight = FontWeight.SemiBold; cell.Classes.Add("subtle"); }
        if (problem) { cell.Foreground = Brushes.IndianRed; cell.FontWeight = FontWeight.SemiBold; }
        ToolTip.SetTip(cell, text);
        Grid.SetColumn(cell, column);
        grid.Children.Add(cell);
    }

    private static Control RowView(Row? row)
    {
        var grid = new Grid { ColumnDefinitions = Columns() };
        if (row is null) return grid;
        AddCell(grid, row.Time, 0);
        AddCell(grid, row.Summary, 1);
        AddCell(grid, row.Place, 2);
        AddCell(grid, row.Result, 3, problem: row.Problem);
        if (row.Entry.UndoneAt is not null) grid.Opacity = 0.6;
        return grid;
    }

    private void OnJournalChanged(object? sender, EventArgs e) => Dispatcher.UIThread.Post(async () => await ReloadAsync());

    private async Task ReloadAsync()
    {
        _all = await Task.Run(_journal.Load);
        _byId = _all.ToDictionary(e => e.Id);
        Fill();
    }

    private void Fill()
    {
        var selected = (_list.SelectedItem as Row)?.Entry.Id;
        var category = (JournalCategory)Math.Max(0, _category.SelectedIndex);
        int days = Periods[Math.Max(0, _period.SelectedIndex)].Days;
        DateTimeOffset since = days == 0 ? new DateTimeOffset(DateTime.Today) : DateTimeOffset.Now.AddDays(-days);
        var rows = _all.Where(e => JournalText.Matches(e, _search.Text, category, since))
            .Select(e => new Row(e,
                e.Time.LocalDateTime.ToString("g", CultureInfo.CurrentCulture),
                JournalText.Summary(e, Find),
                JournalText.Place(e),
                JournalText.ResultLabel(e),
                e.Interrupted || e.Result is JournalResult.Failed))
            .ToList();
        _list.ItemsSource = rows;
        _count.Text = L.F("{0} opération(s)", rows.Count);
        if (rows.FirstOrDefault(r => r.Entry.Id == selected) is { } again) _list.SelectedItem = again;
        ShowSelected();
    }

    private JournalEntry? Find(Guid id) => _byId.GetValueOrDefault(id);

    private JournalEntry? Selected => (_list.SelectedItem as Row)?.Entry;

    private void ShowSelected()
    {
        var entry = Selected;
        _details.Text = entry is null ? L.T("Choisis une opération pour voir tout son détail.") : JournalText.Details(entry, Find);
        _undoButton.IsEnabled = !_busy && entry is { CanUndo: true };
        _goToButton.IsEnabled = !_busy && entry is not null;
        _copyButton.IsEnabled = entry is not null;
    }

    private async Task UndoAsync()
    {
        if (Selected is not { } entry || _busy) return;
        _busy = true;
        ShowSelected();
        try { await _undo(entry); }
        finally { _busy = false; }
        await ReloadAsync();
    }

    private async Task GoToAsync()
    {
        if (Selected is not { } entry || _busy) return;
        Close();
        await _goTo(entry);
    }
}
