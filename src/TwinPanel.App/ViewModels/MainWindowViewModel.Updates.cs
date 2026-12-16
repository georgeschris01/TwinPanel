// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using System.ComponentModel;
using Avalonia.Controls.ApplicationLifetimes;
using CommunityToolkit.Mvvm.Input;
using TwinPanel.App.Services;
using TwinPanel.App.Views;
using TwinPanel.Core.Diagnostics;
using TwinPanel.Core.Settings;
using TwinPanel.Core.Updates;

namespace TwinPanel.App.ViewModels;

/// <summary>Mises à jour de TwinPanel : proposées au démarrage (une fois par jour au plus) ou demandées dans le menu Aide.</summary>
public partial class MainWindowViewModel
{
    private enum UpdateChoice { Install, ShowNotes, Skip, Later }

    /// <summary>Fermer TwinPanel pour finir la mise à jour ; vrai : le relancer nous-mêmes.</summary>
    public event EventHandler<bool>? UpdateExitRequested;

    private static bool IsUpdateError(Exception ex) =>
        ex is HttpRequestException or UpdateException or IOException or UnauthorizedAccessException or InvalidDataException or Win32Exception;

    /// <summary>Au démarrage. Sans Internet ou en cas d'erreur : rien n'est affiché, on réessaiera la prochaine fois.</summary>
    public async Task OfferUpdateAsync(bool failedBefore)
    {
        _ = UpdateService.CleanUpAsync();
        if (failedBefore)
            await _dialogs.ShowErrorAsync(L.T("Mise à jour"), L.T("La mise à jour n'a pas pu remplacer les fichiers de TwinPanel. Ta version actuelle a été remise en place."));
        if (!UpdateService.IsSupported) return;
        var settings = UpdateSettings.Load(AppPaths.DataDirectory);
        if (settings.AutoCheck is null)
        {
            settings.AutoCheck = await _dialogs.ConfirmAsync(L.T("Mises à jour"),
                L.T("Chercher les nouvelles versions de TwinPanel au démarrage, une fois par jour au plus ?\n\nTwinPanel lit la page publique de GitHub, sans rien envoyer de personnel. Rien n'est installé sans ton accord.\n\nCe choix se change dans Options → Mises à jour."));
            settings.Save(AppPaths.DataDirectory);
        }
        if (settings.AutoCheck != true || failedBefore || !settings.IsDue(DateTime.UtcNow)) return;
        UpdateRelease? release;
        try { release = await FindUpdateAsync(settings); }
        catch (Exception ex) when (IsUpdateError(ex))
        {
            AppLog.Exception(LogCategory.Update, L.T("Recherche au démarrage ratée"), ex);
            return;
        }
        if (release is not null && release.Version.ToString() != settings.Skipped) await OfferReleaseAsync(release);
    }

    /// <summary>≡ → Aide → Rechercher une mise à jour : une version ignorée est proposée de nouveau.</summary>
    [RelayCommand]
    private async Task CheckForUpdates()
    {
        if (!UpdateService.IsSupported)
        {
            if (await _dialogs.ConfirmAsync(L.T("Mise à jour"), L.T("Cette copie de TwinPanel ne peut pas se mettre à jour toute seule. Ouvrir la page de téléchargement ?")))
                OpenUpdatePage(UpdateService.DownloadPage);
            return;
        }
        var settings = UpdateSettings.Load(AppPaths.DataDirectory);
        StatusMessage = L.T("Recherche d'une mise à jour…");
        try
        {
            if (await FindUpdateAsync(settings) is { } release)
            {
                StatusMessage = L.F("Nouvelle version : TwinPanel {0}", release.Version);
                await OfferReleaseAsync(release);
            }
            else
            {
                StatusMessage = L.T("TwinPanel est à jour.");
                await _dialogs.ShowListAsync(L.T("Mise à jour"), L.F("TwinPanel {0} est à jour.", UpdateService.VersionText), []);
            }
        }
        catch (Exception ex) when (IsUpdateError(ex))
        {
            AppLog.Exception(LogCategory.Update, L.T("Recherche ratée"), ex);
            StatusMessage = string.Empty;
            await _dialogs.ShowErrorAsync(L.T("Mise à jour"), L.F("La recherche a échoué : {0}", ex.Message));
        }
    }

    private static async Task<UpdateRelease?> FindUpdateAsync(UpdateSettings settings)
    {
        if (!AppVersion.TryParse(UpdateService.VersionText, out var current)) return null;
        using var feed = new UpdateFeed();
        var release = await feed.FindAsync(OperatingSystem.IsWindows(), settings.Channel, current, CancellationToken.None);
        AppLog.Info(LogCategory.Update, release is null
            ? L.F("Recherche d'une mise à jour (canal {0}) : TwinPanel {1} est à jour", settings.Channel, UpdateService.VersionText)
            : L.F("Recherche d'une mise à jour (canal {0}) : version {1} trouvée{2}", settings.Channel, release.Version, release.Prerelease ? L.T(" (préversion)") : string.Empty));
        // Relu : les Options ont pu changer pendant la recherche.
        var saved = UpdateSettings.Load(AppPaths.DataDirectory);
        saved.LastCheckUtc = DateTime.UtcNow;
        saved.Save(AppPaths.DataDirectory);
        return release;
    }

    private async Task OfferReleaseAsync(UpdateRelease release)
    {
        var title = L.F("Nouvelle version : TwinPanel {0}", release.Version);
        var message = L.F("Tu as la version {0}.", UpdateService.VersionText) + Environment.NewLine
            + (release.Prerelease ? L.T("Préversion (version de test) : il peut rester des bugs.") : L.T("Version stable.")) + Environment.NewLine + Environment.NewLine
            + L.T("TwinPanel va la télécharger, la vérifier et l'installer, puis se relancer. Les terminaux ouverts seront fermés.");
        while (true)
        {
            var choice = await _dialogs.ChooseAsync<UpdateChoice>(title, message,
                (L.T("Mettre à jour"), UpdateChoice.Install), (L.T("Voir les nouveautés"), UpdateChoice.ShowNotes),
                (L.T("Ignorer cette version"), UpdateChoice.Skip), (L.T("Plus tard"), UpdateChoice.Later));
            switch (choice)
            {
                case UpdateChoice.ShowNotes:
                    OpenUpdatePage(release.PageUrl.Length > 0 ? release.PageUrl : UpdateService.DownloadPage);
                    continue;
                case UpdateChoice.Skip:
                    var settings = UpdateSettings.Load(AppPaths.DataDirectory);
                    settings.Skipped = release.Version.ToString();
                    settings.Save(AppPaths.DataDirectory);
                    return;
                case UpdateChoice.Install:
                    await InstallUpdateAsync(title, release);
                    return;
                default: return;
            }
        }
    }

    private static void OpenUpdatePage(string url)
    {
        try { ShellService.Open(url); }
        catch (Exception ex) when (ex is Win32Exception or FileNotFoundException) { }
    }

    /// <summary>Ce qui empêche de fermer TwinPanel maintenant ; null : rien.</summary>
    private string? UpdateBlocker()
    {
        if (HasActiveJobs) return L.T("Des copies, transferts ou suppressions sont en cours. Attends leur fin, puis : ≡ → Aide → Rechercher une mise à jour.");
        if (Avalonia.Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
            && desktop.Windows.OfType<EditorWindow>().Any(w => w.DataContext is EditorViewModel { IsModified: true }))
            return L.T("Un fichier ouvert dans l'éditeur n'est pas enregistré. Enregistre-le, puis : ≡ → Aide → Rechercher une mise à jour.");
        if (UpdateService.HasOtherInstance()) return L.T("Une autre fenêtre de TwinPanel est ouverte. Ferme-la, puis : ≡ → Aide → Rechercher une mise à jour.");
        return null;
    }

    private async Task InstallUpdateAsync(string title, UpdateRelease release)
    {
        if (UpdateBlocker() is { } blocker)
        {
            await _dialogs.ShowErrorAsync(title, blocker);
            return;
        }
        try
        {
            UpdateFile? file = null;
            string? path = null;
            if (!await _dialogs.RunWithProgressAsync(title, L.T("Téléchargement…"), async (progress, ct) =>
                {
                    using var feed = new UpdateFeed();
                    file = await feed.GetFileAsync(release, OperatingSystem.IsWindows(), UpdateService.Kind, ct);
                    path = UpdateService.PrepareTarget(file);
                    AppLog.Info(LogCategory.Update, L.F("Téléchargement de la version {0} ({1}, {2})", release.Version, file.Kind, TwinPanel.Core.FileEntry.FormatSize(file.Size)));
                    await feed.DownloadAsync(release, file, path, progress, ct);
                    AppLog.Info(LogCategory.Update, L.T("Téléchargement terminé, fichier vérifié"));
                }))
            {
                AppLog.Info(LogCategory.Update, L.T("Téléchargement arrêté par l'utilisateur"));
                return;
            }
            if (UpdateBlocker() is { } later)
            {
                await _dialogs.ShowErrorAsync(title, later);
                return;
            }
            var outcome = UpdateOutcome.Refused;
            await _dialogs.RunWithProgressAsync(title, L.T("Installation…"), async (_, _) => outcome = await UpdateService.InstallAsync(path!, file!), canCancel: false);
            AppLog.Info(LogCategory.Update, L.F("Installation : {0}", outcome));
            if (outcome == UpdateOutcome.Refused)
                StatusMessage = L.T("Mise à jour annulée : l'autorisation n'a pas été donnée.");
            else
                UpdateExitRequested?.Invoke(this, outcome == UpdateOutcome.ExitAndRestart);
        }
        catch (Exception ex) when (IsUpdateError(ex))
        {
            AppLog.Exception(LogCategory.Update, L.T("Mise à jour ratée"), ex);
            await _dialogs.ShowErrorAsync(title, L.F("La mise à jour a échoué : {0}\n\nTu peux aussi l'installer depuis la page de téléchargement.", ex.Message));
        }
    }
}
