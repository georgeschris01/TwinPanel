// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TwinPanel.App.Services;
using TwinPanel.Core.Compare;
using TwinPanel.Core.Journal;

namespace TwinPanel.App.ViewModels;

/// <summary>Synchronisation automatique : le service, l'indicateur en haut de la fenêtre et son menu.</summary>
public partial class MainWindowViewModel
{
    private AutoSyncService? _autoSync;

    /// <summary>Profils synchronisés automatiquement (menu de l'indicateur).</summary>
    public System.Collections.ObjectModel.ObservableCollection<AutoSyncEntry> AutoSyncEntries => _autoSync?.Entries ?? [];

    [ObservableProperty] private bool _hasAutoSync;
    [ObservableProperty] private bool _autoSyncHasProblem;
    [ObservableProperty] private bool _autoSyncPaused;
    [ObservableProperty] private string _autoSyncLabel = string.Empty;

    /// <summary>Après l'ouverture des onglets : les profils « automatiques » se mettent en route.</summary>
    public void StartAutoSync()
    {
        if (_autoSync is not null) return;
        var states = new AutoSyncStateStore(Path.Combine(Path.GetDirectoryName(_store.FilePath)!, "sync-state"));
        _autoSync = new AutoSyncService(_syncProfiles, states, FromStoredFolder, () => _remote);
        _autoSync.StateChanged += (_, _) => UpdateAutoSyncIndicator();
        _autoSync.Synchronized += RecordAutoSync;
        _autoSync.ShowDetails = ShowAutoSyncEntry;
        OnPropertyChanged(nameof(AutoSyncEntries));
        _autoSync.Start();
    }

    public void StopAutoSync() => _autoSync?.Dispose();

    private void UpdateAutoSyncIndicator()
    {
        var entries = _autoSync?.Entries ?? [];
        HasAutoSync = entries.Count > 0;
        AutoSyncPaused = _autoSync?.IsPaused == true;
        AutoSyncHasProblem = entries.Any(e => e.HasProblem);
        AutoSyncLabel = AutoSyncPaused ? L.T("Synchro auto en pause")
            : entries.Any(e => e.IsRunning) ? L.T("Synchro auto…")
            : AutoSyncHasProblem ? L.T("Synchro auto : à voir")
            : L.T("Synchro auto");
    }

    /// <summary>Ce qui a été copié va dans le journal des opérations (Ctrl+J), avec les problèmes nouveaux.</summary>
    private void RecordAutoSync(AutoSyncEntry entry, string left, string right, AutoSyncResult result)
    {
        var entryLine = NewJournalEntry(JournalKind.Sync, result.Copied.Where(c => !c.Item.IsDirectory)
            .Select(c => CombinePanelPath(c.Action == SyncAction.CopyToRight ? right : left, c.Item.RelativePath)));
        entryLine.AutoSyncProfile = entry.Name;
        var problems = result.NewIssues.Count > 0 ? string.Join(Environment.NewLine, result.NewIssues.Select(i => i.Describe())) : null;
        Journal.Record(entryLine, JournalResult.Done, problems);
        if (result.Copied.Count > 0) _ = RefreshAll();
        if (result.NewIssues.Count > 0)
            StatusMessage = L.F("Synchro auto « {0} » : {1} élément(s) à voir (clic sur « Synchro auto » en haut)", entry.Name, result.NewIssues.Count);
    }

    [RelayCommand] private void AutoSyncNow() => _autoSync?.RunAll();

    [RelayCommand]
    private void ToggleAutoSyncPause()
    {
        if (_autoSync is null) return;
        _autoSync.SetPaused(!_autoSync.IsPaused);
        StatusMessage = _autoSync.IsPaused ? L.T("Synchronisation automatique en pause (jusqu'à la reprise ou la prochaine ouverture de TwinPanel).")
                                           : L.T("Synchronisation automatique reprise.");
    }

    /// <summary>Clic sur un profil du menu : son état et ce qui est laissé de côté.</summary>
    private async Task ShowAutoSyncEntry(AutoSyncEntry entry)
    {
        var lines = entry.Problems.Count > 0 ? entry.Problems : [L.T("Rien à signaler.")];
        await _dialogs.ShowListAsync(L.F("Synchro auto « {0} »", entry.Name), entry.Status, lines);
    }
}
