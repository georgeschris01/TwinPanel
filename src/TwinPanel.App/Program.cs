// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using Avalonia;
using Avalonia.Threading;
using TwinPanel.Core.Diagnostics;

namespace TwinPanel.App;

internal static class Program
{
    /// <summary>Relancer TwinPanel après sa fermeture (changement de langue).</summary>
    public static bool RestartAfterExit { get; set; }

    [STAThread]
    public static void Main(string[] args)
    {
        _ = Environment.ProcessPath; // gardé en mémoire : sous Linux, il change quand une mise à jour remplace le programme
        if (args is [Services.UpdateService.ApplyArgument, _, _])
        {
            Services.UpdateService.ApplyPortable(args);
            return;
        }
        NativeLibraries.UseLibFolder(); // avant tout : les bibliothèques natives de la version publiée sont dans « lib »
        AppDomain.CurrentDomain.UnhandledException += (_, e) => CrashLog.Write(e.ExceptionObject as Exception, fatal: true);
        TaskScheduler.UnobservedTaskException += (_, e) => { CrashLog.Write(e.Exception, fatal: false); e.SetObserved(); };
        try
        {
            // Traductions chargées pour essai par un traducteur (Options → Affichage → Traduire TwinPanel).
            L.LocalDirectory = Path.Combine(TwinPanel.Core.Settings.AppPaths.DataDirectory, "traductions");
            L.Use(L.Resolve(TwinPanel.Core.Settings.SettingsStore.Default.Load().Language, System.Globalization.CultureInfo.CurrentUICulture));
            StartAppLog();
            BuildAvaloniaApp().AfterSetup(_ =>
            {
                // Une erreur imprévue dans l'interface est notée dans crash.log au lieu de fermer TwinPanel.
                Dispatcher.UIThread.UnhandledException += (_, e) =>
                {
                    CrashLog.Write(e.Exception, fatal: false);
                    e.Handled = true;
                };
                HangWatchdog.Start();
                Services.InWindowDragSource.UseUnderWayland();
            }).StartWithClassicDesktopLifetime(args);
            AppLog.Info(LogCategory.Program, L.T("Fermeture de TwinPanel"));
            AppLog.Current?.Close();
            TwinPanel.Core.Settings.AppPaths.CleanUp(); // portable en lecture seule : copie de travail effacée
            // Dans une AppImage, le programme vit dans un dossier temporaire qui disparaît à la fermeture : on repart du fichier AppImage.
            if (RestartAfterExit && (Environment.GetEnvironmentVariable("APPIMAGE") ?? Environment.ProcessPath) is { } program)
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(program) { UseShellExecute = false });
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, fatal: true);
            throw;
        }
    }

    /// <summary>Journal de fonctionnement (« journaux » à côté des réglages) : première ligne avec la version et le système.</summary>
    private static void StartAppLog()
    {
        AppLog.Start(Path.Combine(TwinPanel.Core.Settings.AppPaths.DataDirectory, "journaux"));
        AppLog.Protect(Environment.UserName, Environment.MachineName, Environment.UserDomainName);
        ProtocolTrace.InstallSsh();
        AppLog.Info(LogCategory.Program, L.F("Démarrage de TwinPanel {0} ({1}, {2}, langue {3})", Services.UpdateService.VersionText, SystemText,
            Services.UpdateService.Kind, System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName));
    }

    /// <summary>Système et processeur (« Microsoft Windows 10.0.26300, X64 ») : pour les rapports de bug.</summary>
    public static string SystemText =>
        $"{System.Runtime.InteropServices.RuntimeInformation.OSDescription.Trim()}, {System.Runtime.InteropServices.RuntimeInformation.OSArchitecture}";

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}

/// <summary>
/// Journal des erreurs imprévues : crash.log dans le dossier des réglages (%APPDATA%\TwinPanel, ou Data\ en portable) et à côté du programme.
/// Aucune donnée personnelle n'y est écrite volontairement (seulement le type d'erreur et l'endroit dans le code).
/// </summary>
internal static class CrashLog
{
    public static void Write(Exception? ex, bool fatal)
    {
        if (ex is null) return;
        // Aussi dans le journal de fonctionnement, chemins et noms retirés (crash.log, lui, reste complet).
        AppLog.Exception(LogCategory.Program, fatal ? L.T("Arrêt imprévu") : L.T("Erreur imprévue rattrapée"), ex);
        var text = $"===== {DateTime.Now:yyyy-MM-dd HH:mm:ss} {(fatal ? "ARRÊT" : "erreur rattrapée")} ====={Environment.NewLine}{ex}{Environment.NewLine}{Environment.NewLine}";
        foreach (var dir in new[]
                 {
                     TwinPanel.Core.Settings.AppPaths.DataDirectory,
                     AppContext.BaseDirectory,
                 })
        {
            try
            {
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "crash.log"), text);
            }
            catch (Exception) { /* le journal ne doit jamais provoquer lui-même un plantage */ }
        }
    }
}

/// <summary>
/// Repère les blocages de l'interface : un fil à part vérifie chaque seconde que l'interface répond.
/// Au-delà de 5 secondes sans réponse, il écrit dans crash.log les dernières étapes notées (<see cref="Steps"/>).
/// </summary>
internal static class HangWatchdog
{
    private static readonly object Gate = new();
    private static readonly Queue<string> Recent = new();
    private static long _lastPongTicks = DateTime.UtcNow.Ticks;

    /// <summary>Note une étape (gardée en mémoire, les 40 dernières).</summary>
    public static void Step(string what)
    {
        AppLog.Detail(LogCategory.Program, what);
        lock (Gate)
        {
            Recent.Enqueue($"{DateTime.Now:HH:mm:ss.fff}  {what}");
            while (Recent.Count > 40) Recent.Dequeue();
        }
    }

    public static void Start()
    {
        var thread = new Thread(Run) { IsBackground = true, Name = "Surveillance de l'interface" };
        thread.Start();
    }

    private static void Run()
    {
        bool reported = false;
        double longestPause = 0;
        long seconds = 0;
        while (true)
        {
            Thread.Sleep(1000);
            seconds++;
            Dispatcher.UIThread.Post(() => Interlocked.Exchange(ref _lastPongTicks, DateTime.UtcNow.Ticks));
            var silent = DateTime.UtcNow - new DateTime(Interlocked.Read(ref _lastPongTicks), DateTimeKind.Utc);
            // Mode dépannage : les petits blocages de l'interface (plus d'une seconde et demie), avec leur durée.
            if (silent.TotalSeconds > 1.5) longestPause = Math.Max(longestPause, silent.TotalSeconds);
            else if (longestPause > 0)
            {
                AppLog.Detail(LogCategory.Program, L.F("Interface figée pendant environ {0:0.0} s", longestPause));
                longestPause = 0;
            }
            if (seconds % 300 == 0 && AppLog.DetailEnabled)
                using (var me = System.Diagnostics.Process.GetCurrentProcess())
                    AppLog.Detail(LogCategory.Program, L.F("Mémoire : {0} utilisée, {1} pour .NET, {2} fils d'exécution",
                        TwinPanel.Core.FileEntry.FormatSize(me.WorkingSet64), TwinPanel.Core.FileEntry.FormatSize(GC.GetTotalMemory(false)), me.Threads.Count));
            if (silent > TimeSpan.FromSeconds(5) && !reported)
            {
                reported = true;
                string steps;
                lock (Gate) steps = string.Join(Environment.NewLine, Recent);
                CrashLog.Write(new TimeoutException($"INTERFACE BLOQUÉE depuis {silent.TotalSeconds:0} s. Dernières étapes :{Environment.NewLine}{steps}"), fatal: false);
            }
            else if (silent < TimeSpan.FromSeconds(2) && reported)
            {
                reported = false;
                Step("l'interface répond de nouveau");
            }
        }
    }
}
