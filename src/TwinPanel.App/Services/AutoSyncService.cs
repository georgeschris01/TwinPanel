// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using TwinPanel.Core;
using TwinPanel.Core.Compare;
using TwinPanel.Core.Diagnostics;
using TwinPanel.Core.Remote;

namespace TwinPanel.App.Services;

/// <summary>Un profil synchronisé automatiquement, tel qu'affiché dans le menu de l'indicateur.</summary>
public sealed partial class AutoSyncEntry : ObservableObject
{
    public AutoSyncEntry(SyncProfile profile) => Profile = profile;

    public SyncProfile Profile { get; }
    public string Name => Profile.Name;

    /// <summary>Clic sur le profil dans le menu (la commande est ici : le menu surgissant ne voit pas la fenêtre).</summary>
    public Func<AutoSyncEntry, Task>? ShowDetails { get; set; }

    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private Task Show() => ShowDetails?.Invoke(this) ?? Task.CompletedTask;

    [ObservableProperty] private string _status = L.T("En attente du premier passage");
    [ObservableProperty] private bool _isRunning;
    /// <summary>Conflit, suppression non reproduite ou erreur : l'indicateur passe en orange.</summary>
    [ObservableProperty] private bool _hasProblem;
    /// <summary>Détail des problèmes du dernier passage (une ligne chacun).</summary>
    public IReadOnlyList<string> Problems { get; set; } = [];

    internal DispatcherTimer? Interval;
    internal DispatcherTimer? Debounce;
    internal List<FileSystemWatcher> Watchers { get; } = [];
    /// <summary>Un changement est arrivé pendant un passage : on en refait un juste après.</summary>
    internal bool Pending;
    internal bool Waiting;
}

/// <summary>
/// Synchronisation automatique des profils cochés « Synchroniser automatiquement », tant que TwinPanel est ouvert :
/// un passage peu après le démarrage, après chaque changement d'un dossier du PC (quelques secondes de calme),
/// et toutes les N minutes (seule façon de voir les changements d'un serveur). Un serveur fermé : on attend qu'il soit ouvert.
/// </summary>
public sealed class AutoSyncService : IDisposable
{
    private static readonly TimeSpan Calm = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan FirstDelay = TimeSpan.FromSeconds(15);

    private readonly SyncProfileStore _profiles;
    private readonly AutoSyncStateStore _states;
    private readonly Func<string, string?> _fromStored;
    private readonly Func<RemoteSessionManager?> _sessions;
    private CancellationTokenSource _cts = new();

    /// <param name="fromStored">Chemin de panneau d'un dossier gardé dans un profil ; null si son serveur n'est pas ouvert.</param>
    public AutoSyncService(SyncProfileStore profiles, AutoSyncStateStore states, Func<string, string?> fromStored, Func<RemoteSessionManager?> sessions)
    {
        _profiles = profiles;
        _states = states;
        _fromStored = fromStored;
        _sessions = sessions;
        profiles.Changed += (_, _) => Dispatcher.UIThread.Post(Reload);
    }

    public ObservableCollection<AutoSyncEntry> Entries { get; } = [];

    /// <summary>Un passage a copié quelque chose (pour le journal des opérations) : profil, dossiers, ce qui a été copié.</summary>
    public event Action<AutoSyncEntry, string, string, AutoSyncResult>? Synchronized;
    /// <summary>L'état d'un profil a changé (texte de l'indicateur).</summary>
    public event EventHandler? StateChanged;

    public bool IsPaused { get; private set; }

    /// <summary>Fenêtre du détail d'un profil (fournie par la fenêtre principale).</summary>
    public Func<AutoSyncEntry, Task>? ShowDetails { get; set; }

    public void Start() => Reload();

    public void SetPaused(bool paused)
    {
        IsPaused = paused;
        if (!paused) RunAll();
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>« Synchroniser maintenant » : tous les profils.</summary>
    public void RunAll()
    {
        foreach (var e in Entries) _ = RunAsync(e);
    }

    /// <summary>Une connexion vient d'être ouverte : les profils qui l'attendaient partent tout de suite.</summary>
    public void OnSessionsChanged() => Dispatcher.UIThread.Post(() =>
    {
        foreach (var e in Entries.Where(e => e.Waiting)) _ = RunAsync(e);
    });

    /// <summary>Relit les profils (au démarrage et à chaque changement de la liste).</summary>
    private void Reload()
    {
        StopAll();
        _cts = new CancellationTokenSource();
        foreach (var profile in _profiles.Items.Where(p => p.Auto))
        {
            var entry = new AutoSyncEntry(profile) { ShowDetails = ShowDetails };
            entry.Interval = new DispatcherTimer { Interval = TimeSpan.FromMinutes(Math.Clamp(profile.IntervalMinutes, 1, 1440)) };
            entry.Interval.Tick += (_, _) => _ = RunAsync(entry);
            entry.Interval.Start();
            entry.Debounce = new DispatcherTimer { Interval = FirstDelay };
            entry.Debounce.Tick += (_, _) =>
            {
                entry.Debounce.Stop();
                _ = RunAsync(entry);
            };
            entry.Debounce.Start();
            foreach (var stored in new[] { profile.Left, profile.Right }) Watch(entry, stored);
            Entries.Add(entry);
        }
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Dossier du PC : un changement relance un passage après quelques secondes de calme.</summary>
    private void Watch(AutoSyncEntry entry, string stored)
    {
        if (TwinPanel.Core.Settings.SavedRemoteTab.TryDecode(stored, out _, out _) || !Directory.Exists(stored)) return;
        try
        {
            var w = new FileSystemWatcher(stored)
            {
                IncludeSubdirectories = entry.Profile.Recursive,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
                InternalBufferSize = 64 * 1024,
            };
            void Changed(object? s, FileSystemEventArgs e)
            {
                if (e.Name?.EndsWith(".twinpanel-part", StringComparison.OrdinalIgnoreCase) == true) return;
                Dispatcher.UIThread.Post(() =>
                {
                    if (entry.IsRunning) { entry.Pending = true; return; }
                    entry.Debounce!.Interval = Calm;
                    entry.Debounce.Stop();
                    entry.Debounce.Start();
                });
            }
            w.Changed += Changed;
            w.Created += Changed;
            w.Deleted += Changed;
            w.Renamed += (s, e) => Changed(s, e);
            // Trop de changements d'un coup : la vérification complète rattrape tout.
            w.Error += (s, _) => Changed(s, new FileSystemEventArgs(WatcherChangeTypes.All, stored, null));
            w.EnableRaisingEvents = true;
            entry.Watchers.Add(w);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            // Pas de surveillance possible (partage réseau, dossier spécial) : la vérification toutes les N minutes suffit.
        }
    }

    private async Task RunAsync(AutoSyncEntry entry)
    {
        if (!Entries.Contains(entry)) return; // profil retiré depuis
        if (IsPaused) { entry.Status = L.T("En pause"); return; }
        if (entry.IsRunning) { entry.Pending = true; return; }

        var profile = entry.Profile;
        var logName = LogScrubber.Pseudonym(L.T("profil"), profile.Name);
        if (_fromStored(profile.Left) is not { } left || _fromStored(profile.Right) is not { } right)
        {
            if (!entry.Waiting) AppLog.Info(LogCategory.AutoSync, L.F("{0} : en attente de l'ouverture d'un serveur", logName));
            entry.Waiting = true;
            entry.Status = L.T("En attente : ouvre la connexion du serveur, la synchronisation partira toute seule");
            StateChanged?.Invoke(this, EventArgs.Empty);
            return;
        }
        entry.Waiting = false;
        entry.IsRunning = true;
        entry.Pending = false;
        entry.Status = L.T("Synchronisation en cours…");
        StateChanged?.Invoke(this, EventArgs.Empty);
        var ct = _cts.Token;
        var sessions = _sessions();
        var started = DateTime.UtcNow;
        try
        {
            var result = await Task.Run(async () =>
            {
                await using var ls = ViewModels.SyncViewModel.CreateSide(left, sessions);
                await using var rs = ViewModels.SyncViewModel.CreateSide(right, sessions);
                return await AutoSyncRunner.RunAsync(profile, ls, rs, _states, null, ct);
            }, ct);
            if (!Entries.Contains(entry)) return;
            var files = result.Copied.Count(c => !c.Item.IsDirectory);
            var when = DateTime.Now.ToString("t", CultureInfo.CurrentCulture);
            entry.Problems = result.Issues.Select(i => i.Describe()).ToList();
            entry.HasProblem = result.Issues.Count > 0;
            entry.Status = result.Issues.Count > 0
                ? L.F("À jour à {0} — {1} fichier(s) copié(s), {2} à voir", when, files, result.Issues.Count)
                : L.F("À jour à {0} — {1} fichier(s) copié(s)", when, files);
            var summary = L.F("{0} : passage en {1:0.0} s, {2} fichier(s) copié(s), {3} élément(s) laissé(s) de côté ({4} nouveau(x))",
                logName, (DateTime.UtcNow - started).TotalSeconds, files, result.Issues.Count, result.NewIssues.Count);
            if (result.Copied.Count > 0 || result.NewIssues.Count > 0) AppLog.Info(LogCategory.AutoSync, summary);
            else AppLog.Detail(LogCategory.AutoSync, summary);
            if (result.Copied.Count > 0 || result.NewIssues.Count > 0) Synchronized?.Invoke(entry, left, right, result);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            AppLog.Exception(LogCategory.AutoSync, L.F("{0} : passage raté", logName), ex);
            entry.HasProblem = true;
            entry.Problems = [ex.Message];
            entry.Status = L.F("Erreur : {0}", ex.Message);
        }
        finally
        {
            entry.IsRunning = false;
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
        // Des fichiers ont changé pendant le passage (souvent nos propres copies) : un nouveau passage après un moment de calme.
        if (entry.Pending && Entries.Contains(entry))
        {
            entry.Pending = false;
            entry.Debounce!.Interval = Calm;
            entry.Debounce.Start();
        }
    }

    private void StopAll()
    {
        _cts.Cancel();
        foreach (var e in Entries)
        {
            e.Interval?.Stop();
            e.Debounce?.Stop();
            foreach (var w in e.Watchers) w.Dispose();
            e.Watchers.Clear();
        }
        Entries.Clear();
    }

    public void Dispose()
    {
        StopAll();
        _cts.Dispose();
    }
}
