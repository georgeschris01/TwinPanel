// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using TwinPanel.Core.Settings;

namespace TwinPanel.Core.Terminal;

/// <summary>Programmes qu'on peut lancer dans le terminal intégré : seulement ceux installés sur ce PC.</summary>
public static class TerminalShells
{
    private static string System32 => Environment.GetFolderPath(Environment.SpecialFolder.System);

    /// <summary>Chemin du programme, ou null s'il n'est pas installé.</summary>
    public static string? Find(TerminalShell shell, Func<string, bool>? exists = null, string? path = null)
    {
        exists ??= File.Exists;
        if (!OperatingSystem.IsWindows()) return shell == TerminalShell.UserShell ? LoginShell(exists) : null;
        return shell switch
        {
            TerminalShell.PowerShell => First(exists, Path.Combine(System32, "WindowsPowerShell", "v1.0", "powershell.exe")),
            TerminalShell.PowerShell7 => First(exists, [
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PowerShell", "7", "pwsh.exe"),
                .. OnPath("pwsh.exe", path)]),
            TerminalShell.Cmd => First(exists, Path.Combine(System32, "cmd.exe")),
            TerminalShell.Wsl => First(exists, Path.Combine(System32, "wsl.exe")),
            _ => null,
        };
    }

    private static string? First(Func<string, bool> exists, params string[] candidates) => candidates.FirstOrDefault(exists);

    private static IEnumerable<string> OnPath(string file, string? path) =>
        (path ?? Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(d => Path.Combine(d, file));

    /// <summary>Choix à proposer dans les Options.</summary>
    public static IReadOnlyList<TerminalShell> Installed(Func<string, bool>? exists = null) =>
        [.. Enum.GetValues<TerminalShell>().Where(s => s == TerminalShell.Custom || Find(s, exists) is not null).OrderBy(s => s == TerminalShell.Custom)];

    /// <summary>Le shell de l'utilisateur sous Linux : celui que son compte indique, sinon le plus courant.</summary>
    public static string? LoginShell(Func<string, bool>? exists = null, string? configured = null)
    {
        exists ??= File.Exists;
        configured ??= Environment.GetEnvironmentVariable("SHELL");
        return new[] { configured, "/bin/bash", "/bin/sh" }.FirstOrDefault(s => s is not null && s.StartsWith('/') && exists(s));
    }

    /// <summary>Programme à lancer sous Linux. Un réglage venu d'ailleurs ou un programme disparu donne le shell habituel.</summary>
    public static string LinuxProgram(TerminalSettings settings, Func<string, bool>? exists = null, string? configured = null)
    {
        exists ??= File.Exists;
        if (settings.IntegratedShell == TerminalShell.Custom)
        {
            var custom = settings.IntegratedShellPath.Trim().Trim('"');
            if (custom.Length > 0 && exists(custom)) return custom;
        }
        return LoginShell(exists, configured) ?? throw new IOException(L.T("Aucun shell trouvé sur ce système."));
    }

    /// <summary>La connexion qui convient au système.</summary>
    public static ITerminalConnection Connect(TerminalSettings settings, string directory, int columns, int rows)
    {
        if (OperatingSystem.IsWindows())
        {
            var key = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
            var program = Program(settings, File.Exists);
            return new ConPtyConnection(CommandLine(settings, folderKey: key), directory, columns, rows, key,
                Is(program, "cmd") ? new Dictionary<string, string> { ["PROMPT"] = CmdPrompt(key, Environment.GetEnvironmentVariable("PROMPT")) } : null);
        }
        if (OperatingSystem.IsLinux()) return new UnixPtyConnection(LinuxProgram(settings), [], directory, columns, rows);
        throw new PlatformNotSupportedException();
    }

    /// <summary>
    /// Ligne de commande à lancer. Si le programme choisi n'existe plus, on prend le premier qui marche
    /// (PowerShell, puis cmd) plutôt que de laisser un terminal vide.
    /// </summary>
    public static string CommandLine(TerminalSettings settings, Func<string, bool>? exists = null, string? folderKey = null)
    {
        var program = Program(settings, exists ?? File.Exists);
        bool custom = settings.IntegratedShell == TerminalShell.Custom && program == CustomPath(settings);
        var line = Quote(program);
        if (!Is(program, "powershell") && !Is(program, "pwsh")) return line;
        if (!custom) line += " -NoLogo";
        return folderKey is null ? line : $"{line} -NoExit -Command \"{PowerShellPrompt(folderKey)}\"";
    }

    /// <summary>Message invisible par lequel PowerShell et cmd disent leur dossier, à chaque invite. Numéro propre à TwinPanel.</summary>
    public const string FolderCode = "7717";

    /// <summary>
    /// Ajouté à l'invite de PowerShell après le profil de l'utilisateur, qui n'est pas modifié : son invite est appelée telle quelle.
    /// Sans guillemets doubles : ce texte est lui-même entre guillemets dans la ligne de commande.
    /// </summary>
    internal static string PowerShellPrompt(string key) =>
        "$global:__TwinPanelPrompt = $function:prompt; function global:prompt { $t = & $global:__TwinPanelPrompt; "
        + $"try {{ $Host.UI.Write([char]27 + ']{FolderCode};{key};' + $ExecutionContext.SessionState.Path.CurrentFileSystemLocation.ProviderPath + [char]27 + '\\') }} catch {{ }}; $t }}";

    /// <summary>Invite de cmd : le message, puis l'invite habituelle.</summary>
    internal static string CmdPrompt(string key, string? usual) =>
        $"$e]{FolderCode};{key};$P$e\\{(string.IsNullOrEmpty(usual) ? "$P$G" : usual)}";

    private static bool Is(string program, string name) =>
        string.Equals(Path.GetFileNameWithoutExtension(program), name, StringComparison.OrdinalIgnoreCase);

    private static string CustomPath(TerminalSettings settings) => settings.IntegratedShellPath.Trim().Trim('"');

    private static string Program(TerminalSettings settings, Func<string, bool> exists)
    {
        if (settings.IntegratedShell == TerminalShell.Custom)
        {
            var custom = CustomPath(settings);
            if (custom.Length > 0 && exists(custom)) return custom;
        }
        else if (Find(settings.IntegratedShell, exists) is { } chosen) return chosen;

        foreach (var shell in new[] { TerminalShell.PowerShell, TerminalShell.Cmd })
            if (Find(shell, exists) is { } fallback) return fallback;
        return "cmd.exe";
    }

    private static string Quote(string file) => file.Contains(' ', StringComparison.Ordinal) ? $"\"{file}\"" : file;
}
