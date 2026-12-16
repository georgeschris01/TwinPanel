// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using System.Diagnostics;

namespace TwinPanel.Core.Updates;

/// <summary>
/// Installation d'un .deb ou d'un .rpm : le système demande le mot de passe (pkexec), TwinPanel ne le voit jamais.
/// Le fichier est d'abord copié dans un dossier de l'administrateur puis recontrôlé là : personne ne peut le changer entre les deux.
/// </summary>
public static class LinuxPackageInstall
{
    /// <summary>$1 : fichier, $2 : empreinte, $3 : deb ou rpm. Code 90 : empreinte différente.</summary>
    internal const string Script = """
        set -eu
        umask 077
        d=$(mktemp -d /var/tmp/twinpanel-update.XXXXXXXX)
        trap 'rm -rf "$d"' EXIT
        cp -- "$1" "$d/twinpanel.$3"
        echo "$2  $d/twinpanel.$3" | sha256sum -c --status || exit 90
        chmod 755 "$d"
        chmod 644 "$d/twinpanel.$3"
        if [ "$3" = deb ]; then
            DEBIAN_FRONTEND=noninteractive apt-get install -y "$d/twinpanel.deb"
        else
            dnf install -y "$d/twinpanel.rpm"
        fi
        """;

    public static ProcessStartInfo StartInfo(string file, string sha256, UpdateKind kind)
    {
        var info = new ProcessStartInfo("pkexec") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in new[] { "/bin/sh", "-c", Script.ReplaceLineEndings("\n"), "sh", file, sha256, kind == UpdateKind.Deb ? "deb" : "rpm" })
            info.ArgumentList.Add(a);
        return info;
    }

    /// <summary>Faux : mot de passe refusé ou demande fermée.</summary>
    public static async Task<bool> RunAsync(string file, string sha256, UpdateKind kind)
    {
        using var process = Process.Start(StartInfo(file, sha256, kind)) ?? throw new IOException("pkexec");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = await process.StandardError.ReadToEndAsync().ConfigureAwait(false);
        await output.ConfigureAwait(false);
        await process.WaitForExitAsync().ConfigureAwait(false);
        switch (process.ExitCode)
        {
            case 0: return true;
            case 126 or 127: return false;
            case 90: throw UpdateFeed.WrongFile();
            default:
                var last = error.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault() ?? process.ExitCode.ToString();
                throw new UpdateException(L.F("Le système n'a pas pu installer le paquet : {0}", last));
        }
    }
}

/// <summary>Reconnaît la façon dont TwinPanel est installé.</summary>
public static class UpdateTarget
{
    /// <param name="installedSetup">Windows : ce dossier est celui d'une installation faite par l'installateur.</param>
    public static UpdateKind Detect(bool windows, string baseDirectory, bool portable, bool readOnlyPortable, bool installedSetup, string? appImage, Func<string, bool> exists)
    {
        if (windows) return readOnlyPortable ? UpdateKind.None : portable ? UpdateKind.Portable : installedSetup ? UpdateKind.Setup : UpdateKind.None;
        if (!string.IsNullOrEmpty(appImage) && exists(appImage)) return UpdateKind.AppImage;
        if (baseDirectory.TrimEnd('/') != "/usr/lib/twinpanel" || !exists("/usr/bin/pkexec")) return UpdateKind.None;
        if (exists("/var/lib/dpkg/info/twinpanel.list")) return exists("/usr/bin/apt-get") ? UpdateKind.Deb : UpdateKind.None;
        return exists("/usr/bin/dnf") ? UpdateKind.Rpm : UpdateKind.None;
    }
}
