// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.Versioning;
using Microsoft.Win32;
using TwinPanel.Core.Settings;
using TwinPanel.Core.Updates;

namespace TwinPanel.App.Services;

/// <summary>Suite donnée à une installation réussie.</summary>
internal enum UpdateOutcome { Refused, ExitAndRestart, ExitOnly }

/// <summary>Installation d'une mise à jour selon la façon dont TwinPanel est installé. Le fichier est vérifié avant d'être utilisé.</summary>
internal static class UpdateService
{
    public const string ApplyArgument = "--apply-update", FailedArgument = "--update-failed";
    public const string DownloadPage = "https://github.com/" + TwinPanel.Core.About.DownloadCount.Repository + "/releases";
    /// <summary>Identifiant de l'installateur (installer/TwinPanel.iss).</summary>
    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{148AA9F1-8428-46AD-9082-858121CBFB5E}_is1";
    private const string TempPrefix = "TwinPanel-update-";

    /// <summary>Setup et portable : gardé ouvert pour que personne ne change l'installateur vérifié avant qu'il démarre.</summary>
    private static FileStream? s_locked;

    /// <summary>Numéro complet, « -beta » compris ; ce qui suit « + » est la référence du commit.</summary>
    public static string VersionText { get; } =
        (typeof(UpdateService).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "?").Split('+')[0];

    public static UpdateKind Kind { get; } = Detect();

    /// <summary>Faux aussi quand TwinPanel est compilé sans clé publique (les mises à jour ne pourraient pas être vérifiées).</summary>
    public static bool IsSupported => Kind != UpdateKind.None && UpdateSignature.PublicKeys.Length > 0;

    private static UpdateKind Detect() => UpdateTarget.Detect(OperatingSystem.IsWindows(), AppContext.BaseDirectory, AppPaths.IsPortable, AppPaths.Current.ReadOnlyCopy,
        OperatingSystem.IsWindows() && InstalledHive() is not null, Environment.GetEnvironmentVariable("APPIMAGE"), File.Exists);

    [SupportedOSPlatform("windows")]
    private static RegistryHive? InstalledHive()
    {
        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
                using var key = root.OpenSubKey(UninstallKey);
                if (key?.GetValue("InstallLocation") is string path && SameFolder(path, AppContext.BaseDirectory)) return hive;
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        }
        return null;
    }

    private static bool SameFolder(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(a.Trim('"')), Path.TrimEndingDirectorySeparator(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>Une autre fenêtre de ce même TwinPanel est ouverte : elle pourrait être en plein transfert.</summary>
    public static bool HasOtherInstance()
    {
        bool found = false;
        foreach (var p in Process.GetProcessesByName(Process.GetCurrentProcess().ProcessName))
            using (p)
            {
                if (p.Id == Environment.ProcessId) continue;
                try { found |= string.Equals(p.MainModule?.FileName, Environment.ProcessPath, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal); }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { } // fermé entre-temps, ou d'un autre compte
            }
        return found;
    }

    /// <summary>Où télécharger : à côté du programme en portable et en AppImage (rien ailleurs sur le PC), sinon dans le dossier temporaire.</summary>
    public static string PrepareTarget(UpdateFile file)
    {
        if (Kind == UpdateKind.AppImage) return Environment.GetEnvironmentVariable("APPIMAGE")! + ".twinpanel-part";
        var folder = Kind == UpdateKind.Portable
            ? Path.Combine(AppContext.BaseDirectory, PortableSwap.StageName)
            : Directory.CreateTempSubdirectory(TempPrefix).FullName;
        if (Kind == UpdateKind.Portable && Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, file.Name);
    }

    public static async Task<UpdateOutcome> InstallAsync(string path, UpdateFile file)
    {
        switch (Kind)
        {
            case UpdateKind.Setup when OperatingSystem.IsWindows():
                s_locked?.Dispose();
                s_locked = UpdateFeed.OpenVerified(path, file);
                return await RunSetupAsync(path) ? UpdateOutcome.ExitOnly : UpdateOutcome.Refused;

            case UpdateKind.Portable:
                var stage = Path.GetDirectoryName(path)!;
                await Task.Run(() =>
                {
                    using (var zip = UpdateFeed.OpenVerified(path, file)) PortableSwap.Extract(zip, stage);
                    File.Delete(path);
                });
                // La nouvelle version attend la fermeture de celle-ci, la remplace, puis la relance.
                var apply = new ProcessStartInfo(Path.Combine(stage, PortableSwap.Program)) { UseShellExecute = false, WorkingDirectory = AppContext.BaseDirectory };
                foreach (var a in new[] { ApplyArgument, Environment.ProcessId.ToString(), AppContext.BaseDirectory }) apply.ArgumentList.Add(a);
                Process.Start(apply)?.Dispose();
                return UpdateOutcome.ExitOnly;

            case UpdateKind.AppImage when !OperatingSystem.IsWindows():
                await Task.Run(() => { using (UpdateFeed.OpenVerified(path, file)) { } });
                var image = Environment.GetEnvironmentVariable("APPIMAGE")!;
                File.SetUnixFileMode(path, File.GetUnixFileMode(image) | UnixFileMode.UserExecute);
                File.Move(path, image, overwrite: true); // l'ancienne, en cours, reste lisible jusqu'à la fermeture
                return UpdateOutcome.ExitAndRestart;

            case UpdateKind.Deb or UpdateKind.Rpm:
                return await LinuxPackageInstall.RunAsync(path, file.Sha256, Kind) ? UpdateOutcome.ExitAndRestart : UpdateOutcome.Refused;

            default: return UpdateOutcome.Refused;
        }
    }

    /// <summary>Lance l'installateur et attend qu'il ait reçu l'accord de Windows. Faux : accord refusé, TwinPanel reste ouvert.</summary>
    [SupportedOSPlatform("windows")]
    private static async Task<bool> RunSetupAsync(string path)
    {
        var info = new ProcessStartInfo(path) { UseShellExecute = true };
        foreach (var a in new[] { "/SP-", "/SILENT", "/SUPPRESSMSGBOXES", "/NORESTART", InstalledHive() == RegistryHive.CurrentUser ? "/CURRENTUSER" : "/ALLUSERS", $"/TWINPANELPID={Environment.ProcessId}" })
            info.ArgumentList.Add(a);
        Process? setup;
        try { setup = Process.Start(info); }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { return false; } // ERROR_CANCELLED
        if (setup is null) return false;
        using (setup)
            while (!setup.HasExited)
            {
                // L'installateur crée ce repère une fois autorisé (InitializeSetup), puis attend que TwinPanel se ferme.
                try
                {
                    if (Mutex.TryOpenExisting($"TwinPanelUpdate-{Environment.ProcessId}", out var mutex))
                    {
                        mutex.Dispose();
                        return true;
                    }
                }
                catch (UnauthorizedAccessException) { return true; } // il existe, chez l'administrateur
                await Task.Delay(200);
            }
        return false;
    }

    /// <summary>Lancé par la version portable précédente (« --apply-update numéro dossier »), depuis le dossier de la mise à jour.</summary>
    public static void ApplyPortable(string[] args)
    {
        var target = args[2];
        var stage = AppContext.BaseDirectory;
        // Seulement le dossier prévu, à l'intérieur de la version portable à remplacer.
        if (!SameFolder(stage, Path.Combine(target, PortableSwap.StageName)) || !File.Exists(Path.Combine(target, AppPaths.PortableMarker))) return;
        try
        {
            using var old = Process.GetProcessById(int.Parse(args[1]));
            old.WaitForExit(60_000);
        }
        catch (ArgumentException) { } // déjà fermé
        bool done = false;
        for (int attempt = 0; attempt < 10 && !done; attempt++)
        {
            try
            {
                PortableSwap.Apply(stage, target);
                done = true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(1000); // antivirus ou fichier pas encore libéré
            }
        }
        var restart = new ProcessStartInfo(Path.Combine(target, PortableSwap.Program)) { UseShellExecute = false, WorkingDirectory = target };
        if (!done) restart.ArgumentList.Add(FailedArgument);
        Process.Start(restart)?.Dispose();
    }

    /// <summary>Restes des mises à jour précédentes, effacés sans gêner le démarrage.</summary>
    public static async Task CleanUpAsync()
    {
        await Task.Delay(TimeSpan.FromSeconds(5));
        await Task.Run(() =>
        {
            if (Kind == UpdateKind.Portable && !HasOtherInstance()) PortableSwap.CleanUp(AppContext.BaseDirectory);
            try
            {
                // Plus d'un jour : pas celui qu'une autre fenêtre est en train de télécharger.
                foreach (var dir in Directory.EnumerateDirectories(Path.GetTempPath(), TempPrefix + "*"))
                    if (DateTime.UtcNow - Directory.GetLastWriteTimeUtc(dir) > TimeSpan.FromDays(1)) Directory.Delete(dir, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        });
    }
}
