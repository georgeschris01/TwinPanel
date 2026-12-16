// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace TwinPanel.Core;

/// <summary>Capacité d'un disque (PC ou serveur) : taille totale et place libre pour l'utilisateur, en octets.</summary>
/// <param name="Name">Nom court affiché devant (« C: », « / », nom de montage) ; vide pour un serveur.</param>
public sealed record DiskUsage(long Total, long Free, string Name = "")
{
    /// <summary>À partir de cette part utilisée, la jauge passe au rouge.</summary>
    public const double AlmostFullFraction = 0.9;

    public long Used => Math.Max(0, Total - Free);
    public double UsedFraction => Total > 0 ? Math.Clamp((double)Used / Total, 0, 1) : 0;
    public int UsedPercent => (int)Math.Round(UsedFraction * 100, MidpointRounding.AwayFromZero);
    public bool IsAlmostFull => UsedFraction >= AlmostFullFraction;

    /// <summary>« C: 120 Go libres sur 476 Go » (sans nom pour un serveur).</summary>
    public string Text => (Name.Length > 0 ? Name + "  " : string.Empty)
        + L.F("{0} libres sur {1}", FileEntry.FormatSize(Free), FileEntry.FormatSize(Total));

    /// <summary>Détail pour l'infobulle.</summary>
    public string Details => L.F("Utilisé : {0} ({1} %)\nLibre : {2}\nTotal : {3}",
        FileEntry.FormatSize(Used), UsedPercent, FileEntry.FormatSize(Free), FileEntry.FormatSize(Total));

    /// <summary>Valeurs incohérentes (taille nulle, libre plus grand que le total) : pas d'affichage.</summary>
    public static DiskUsage? Valid(long total, long free, string name = "") =>
        total > 0 && free >= 0 && free <= total ? new DiskUsage(total, free, name) : null;

    // ---- Disques du PC ----

    /// <summary>Disque qui contient ce dossier du PC (lettre, partage réseau, point de montage sous Linux) ; null si inconnu.</summary>
    public static DiskUsage? ForLocalPath(string path)
    {
        try
        {
            if (path.Length == 0) return null;
            if (OperatingSystem.IsWindows())
            {
                var root = Path.GetPathRoot(Path.GetFullPath(path));
                if (string.IsNullOrEmpty(root)) return null;
                var name = root.StartsWith(@"\\", StringComparison.Ordinal) ? root.TrimEnd('\\') : root.TrimEnd('\\', '/');
                return WindowsSpace(root, name);
            }
            var mount = LocalDisks.Containing(path, DriveInfo.GetDrives().Select(d => d.Name));
            if (mount is null) return null;
            var d = new DriveInfo(mount);
            return d.IsReady ? Valid(d.TotalSize, d.AvailableFreeSpace, LocalDisks.ShortName(mount)) : null;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException) { return null; }
    }

    /// <summary>Marche aussi pour un partage réseau (\\serveur\partage), que DriveInfo ne sait pas lire.</summary>
    [SupportedOSPlatform("windows")]
    private static DiskUsage? WindowsSpace(string root, string name)
    {
        if (!NativeMethods.GetDiskFreeSpaceExW(root, out var available, out var total, out _)) return null;
        return Valid((long)Math.Min(total, long.MaxValue), (long)Math.Min(available, long.MaxValue), name);
    }

    [SupportedOSPlatform("windows")]
    private static class NativeMethods
    {
        [DllImport("kernel32.dll", EntryPoint = "GetDiskFreeSpaceExW", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetDiskFreeSpaceExW(string directoryName, out ulong freeBytesAvailable, out ulong totalBytes, out ulong totalFreeBytes);
    }

    // ---- Serveurs ----

    /// <summary>Réponse « statvfs » de SFTP : nombres de blocs, comptés dans la taille de bloc de base.</summary>
    public static DiskUsage? FromBlocks(ulong blockSize, ulong totalBlocks, ulong availableBlocks)
    {
        if (blockSize == 0 || totalBlocks == 0) return null;
        try { return Valid(checked((long)(blockSize * totalBlocks)), checked((long)(blockSize * availableBlocks))); }
        catch (OverflowException) { return null; }
    }

    /// <summary>Commande pour un serveur SSH (format POSIX, en Kio) ; le chemin est déjà entre apostrophes.</summary>
    public static string DfCommand(string quotedPath) => $"df -Pk {quotedPath} 2>/dev/null";

    /// <summary>
    /// Lit la sortie de « df -Pk » : « Sys. de fichiers, Total, Utilisé, Disponible, Capacité %, Monté sur ».
    /// Le nom du système de fichiers et le point de montage peuvent contenir des espaces : on se repère au « % ».
    /// </summary>
    public static DiskUsage? ParseDf(string? output)
    {
        foreach (var raw in (output ?? string.Empty).Split('\n').Skip(1))
        {
            var words = raw.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            for (int i = 3; i < words.Length; i++)
            {
                if (!words[i].EndsWith('%')) continue;
                if (!long.TryParse(words[i - 3], NumberStyles.None, CultureInfo.InvariantCulture, out var total)
                    || !long.TryParse(words[i - 1], NumberStyles.None, CultureInfo.InvariantCulture, out var available)) continue;
                try { return Valid(checked(total * 1024), checked(available * 1024)); }
                catch (OverflowException) { return null; }
            }
        }
        return null;
    }

    /// <summary>WebDAV (RFC 4331) : place disponible et place utilisée ; l'une des deux absente ou négative : inconnu.</summary>
    public static DiskUsage? FromQuota(string? available, string? used)
    {
        if (!long.TryParse(available, NumberStyles.Integer, CultureInfo.InvariantCulture, out var free)
            || !long.TryParse(used, NumberStyles.Integer, CultureInfo.InvariantCulture, out var taken)
            || free < 0 || taken < 0) return null;
        try { return Valid(checked(free + taken), free); }
        catch (OverflowException) { return null; }
    }
}

/// <summary>Serveur capable de dire la capacité du disque qui contient un dossier.</summary>
public interface IServerDiskSpace
{
    /// <summary>Null si le serveur ne le dit pas (extension absente, commandes refusées).</summary>
    Task<DiskUsage?> GetDiskSpaceAsync(string path, CancellationToken ct);
}
