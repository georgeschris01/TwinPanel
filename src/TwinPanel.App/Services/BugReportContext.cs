// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using TwinPanel.Core.Diagnostics;
using TwinPanel.Core.Settings;
using TwinPanel.Core.Updates;

namespace TwinPanel.App.Services;

/// <summary>
/// Le tableau « Environnement » et les réglages modifiés d'un rapport de bug, et le résumé noté quand le mode dépannage
/// s'allume. Rien qui désigne une personne, un dossier ou un serveur.
/// </summary>
public static class BugReportContext
{
    public static BugReportInfo Build(TopLevel? window)
    {
        IReadOnlyList<string> settings;
        try { settings = SettingsSummary.Describe(SettingsStore.Default.Load()); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { settings = [L.T("(réglages illisibles)")]; }
        return new BugReportInfo(UpdateService.VersionText, Program.SystemText, Environment(window), settings);
    }

    public static IReadOnlyList<(string Label, string Value)> Environment(TopLevel? window)
    {
        var list = new List<(string, string)>
        {
            (L.T("Installation"), Installation()),
            (L.T("Canal des mises à jour"), Channel()),
            (L.T("Langue"), L.Language),
            (".NET", $"{RuntimeInformation.FrameworkDescription} ({RuntimeInformation.ProcessArchitecture})"),
            (L.T("Interface"), $"Avalonia {typeof(Avalonia.Application).Assembly.GetName().Version?.ToString(3)}"),
        };
        if (window is not null)
            list.Add((L.T("Mise à l'échelle"), L.F("écran {0:0} %, TwinPanel {1} %", window.RenderScaling * 100, SafeUiScale())));
        if (OperatingSystem.IsLinux())
        {
            var desktop = System.Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP");
            var session = System.Environment.GetEnvironmentVariable("XDG_SESSION_TYPE");
            list.Add((L.T("Bureau"), $"{(string.IsNullOrEmpty(desktop) ? "?" : desktop)}, {(string.IsNullOrEmpty(session) ? "?" : session)}"));
        }
        using (var me = Process.GetCurrentProcess())
            list.Add((L.T("Mémoire utilisée"), TwinPanel.Core.FileEntry.FormatSize(me.WorkingSet64)));
        list.Add((L.T("Mode dépannage"), AppLog.DetailEnabled ? L.T("activé") : L.T("arrêté")));
        return list;
    }

    private static string Installation() => UpdateService.Kind switch
    {
        UpdateKind.Setup => L.T("installée (installateur Windows)"),
        UpdateKind.Portable => L.T("portable"),
        UpdateKind.Deb => L.T("paquet .deb"),
        UpdateKind.Rpm => L.T("paquet .rpm"),
        UpdateKind.AppImage => "AppImage",
        _ => AppPaths.IsPortable ? L.T("portable") : L.T("autre (compilée ou copiée)"),
    };

    private static string Channel()
    {
        try { return UpdateSettings.Load(AppPaths.DataDirectory).Channel == UpdateChannel.Preview ? L.T("Préversions") : L.T("Stable"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return "?"; }
    }

    private static int SafeUiScale()
    {
        try { return SettingsStore.Default.Load().Appearance.UiScale; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return 100; }
    }

    /// <summary>Mode dépannage allumé : le système, l'environnement et les réglages modifiés, une fois (A5, A6).</summary>
    public static void LogSnapshot(TopLevel? window)
    {
        var info = Build(window);
        AppLog.Detail(LogCategory.Program, L.F("Système : {0}", info.System));
        foreach (var (label, value) in info.Environment) AppLog.Detail(LogCategory.Program, $"{label} : {value}");
        AppLog.Detail(LogCategory.Program, info.ChangedSettings.Count == 0
            ? L.T("Réglages : ceux d'origine")
            : L.F("Réglages modifiés : {0}", string.Join(" ; ", info.ChangedSettings)));
    }
}
