// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TwinPanel.Core;

namespace TwinPanel.App.ViewModels;

/// <summary>Une carte de la vue « Ce PC » : un disque, sa jauge et sa place libre.</summary>
public sealed class DriveCardViewModel(DriveScanner.DriveSnapshot drive)
{
    public string Root => drive.Root;
    public string Label => drive.Label;
    public string Volume => drive.Volume;
    public string IconKey => drive.IconKey;
    public DiskUsage? Usage => drive.Usage;
    public bool HasGauge => Usage is not null;
    public double UsedPercent => (Usage?.UsedFraction ?? 0) * 100;
    public bool IsAlmostFull => Usage?.IsAlmostFull == true;
    public string SpaceText => Usage is { } u ? L.F("{0} libres sur {1}", FileEntry.FormatSize(u.Free), FileEntry.FormatSize(u.Total)) : string.Empty;
    public string Tooltip => Usage is { } u ? $"{Root}\n{u.Details}" : Root;
    public Geometry? Icon => Application.Current?.TryGetResource(IconKey, null, out var g) == true ? g as Geometry : null;
}

/// <summary>Capacité du disque affiché (bas du panneau) et vue « Ce PC ».</summary>
public partial class FilePanelViewModel
{
    /// <summary>Capacité du disque d'un serveur (chemin du panneau) : branché par la fenêtre principale ; null s'il ne la donne pas.</summary>
    public static Func<string, CancellationToken, Task<DiskUsage?>>? RemoteDiskSpace { get; set; }

    /// <summary>Un serveur n'est pas interrogé plus souvent (la lecture du PC, elle, suit la barre des lecteurs).</summary>
    private static readonly TimeSpan RemoteDiskDelay = TimeSpan.FromSeconds(30);

    /// <summary>Disque du dossier affiché ; null : inconnu (corbeille, FTP, serveur qui ne le dit pas).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDisk), nameof(DiskText), nameof(DiskTooltip), nameof(DiskUsedPercent), nameof(DiskAlmostFull))]
    private DiskUsage? _disk;

    public bool HasDisk => Disk is not null;
    public string DiskText => Disk?.Text ?? string.Empty;
    public string DiskTooltip => Disk is { } d ? (d.Name.Length > 0 ? L.F("Disque {0}", d.Name) + "\n" : string.Empty) + d.Details : string.Empty;
    public double DiskUsedPercent => (Disk?.UsedFraction ?? 0) * 100;
    public bool DiskAlmostFull => Disk?.IsAlmostFull == true;

    private string _diskPath = string.Empty;
    private DateTime _diskReadUtc;
    private CancellationTokenSource? _diskCts;

    /// <summary>Relit la capacité du disque affiché (changement de dossier, ou relecture des lecteurs).</summary>
    private void UpdateDiskInfo() => _ = UpdateDiskInfoAsync();

    private async Task UpdateDiskInfoAsync()
    {
        var path = Current.CurrentPath;
        bool samePath = string.Equals(path, _diskPath, StringComparison.Ordinal);
        bool remote = TwinPanel.Core.Remote.PanelRemotePath.TryParse(path, out _);
        // Serveur : pas plus d'une demande toutes les 30 secondes pour le même dossier.
        if (remote && samePath && DateTime.UtcNow - _diskReadUtc < RemoteDiskDelay) return;
        if (!samePath) Disk = null;
        _diskPath = path;
        _diskReadUtc = DateTime.UtcNow;
        _diskCts?.Cancel();
        var cts = _diskCts = new CancellationTokenSource();

        DiskUsage? usage = null;
        try
        {
            if (remote) usage = RemoteDiskSpace is { } read ? await read(path, cts.Token) : null;
            else if (LocalFolderOf(path) is { } local) usage = await Task.Run(() => DiskUsage.ForLocalPath(local), cts.Token);
        }
        catch (OperationCanceledException) { return; }
        if (cts.IsCancellationRequested || !string.Equals(Current.CurrentPath, path, StringComparison.Ordinal)) return;
        Disk = usage;
    }

    /// <summary>Dossier du PC qui porte ce chemin : l'archive elle-même pour un dossier d'archive ; rien pour la corbeille.</summary>
    private static string? LocalFolderOf(string path)
    {
        if (path.Length == 0 || TwinPanel.Core.Trash.RecycleBin.IsPanelPath(path) || TwinPanel.Core.Trash.RecycleBin.ItemRootOf(path) is not null) return null;
        if (TwinPanel.Core.Archives.ArchivePath.TrySplit(path, out var archive, out _)) return archive;
        return path;
    }

    // ---- Vue « Ce PC » (bouton au début de la barre des lecteurs, Alt+F1) ----

    /// <summary>Le panneau montre les disques du PC, avec leur jauge, à la place de la liste des fichiers.</summary>
    [ObservableProperty] private bool _isDrivesView;
    public ObservableCollection<DriveCardViewModel> DriveCards { get; } = [];

    partial void OnIsDrivesViewChanged(bool value)
    {
        if (value)
        {
            IsQuickView = false;
            RebuildDriveCards();
            RefreshDrives();
        }
        UpdateDriveHighlight();
    }

    [RelayCommand]
    public void ToggleDrivesView()
    {
        Activate();
        IsDrivesView = !IsDrivesView;
    }

    [RelayCommand]
    private async Task OpenDriveCard(DriveCardViewModel? card)
    {
        if (card is null) return;
        IsDrivesView = false;
        await Current.NavigateAsync(card.Root);
    }

    private void RebuildDriveCards()
    {
        if (!IsDrivesView) return;
        var cards = _drives.Select(d => new DriveCardViewModel(d)).ToList();
        if (cards.Select(c => $"{c.Root}|{c.Volume}|{c.Usage}").SequenceEqual(DriveCards.Select(c => $"{c.Root}|{c.Volume}|{c.Usage}"))) return;
        DriveCards.Clear();
        foreach (var c in cards) DriveCards.Add(c);
    }
}
