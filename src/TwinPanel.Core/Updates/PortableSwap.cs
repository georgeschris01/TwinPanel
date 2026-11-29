// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using System.IO.Compression;

namespace TwinPanel.Core.Updates;

/// <summary>
/// Remplacement du programme de la version portable. Seuls TwinPanel.exe, lib et Documents sont touchés : jamais Data ni portable.txt.
/// En cas d'échec, tout ce qui a été remplacé est remis en place.
/// </summary>
public static class PortableSwap
{
    public const string StageName = ".twinpanel-update";
    public const string OldSuffix = ".twinpanel-old";
    public const string Program = "TwinPanel.exe";
    private const string ZipRoot = "TwinPanel/";
    private static readonly string[] Folders = ["lib", "Documents"];

    private static bool IsProgramFile(string relative) =>
        relative == Program || Folders.Any(f => relative.StartsWith(f + "/", StringComparison.Ordinal));

    /// <summary>Décompresse le .zip (déjà vérifié) dans stage ; ce qui n'est pas le programme est laissé de côté.</summary>
    public static void Extract(Stream zip, string stage)
    {
        var root = Path.GetFullPath(stage) + Path.DirectorySeparatorChar;
        using var archive = new ZipArchive(zip, ZipArchiveMode.Read, leaveOpen: true);
        foreach (var entry in archive.Entries)
        {
            if (!entry.FullName.StartsWith(ZipRoot, StringComparison.Ordinal) || entry.FullName.EndsWith('/')) continue;
            var relative = entry.FullName[ZipRoot.Length..];
            if (!IsProgramFile(relative)) continue;
            var target = Path.GetFullPath(Path.Combine(stage, relative));
            if (!target.StartsWith(root, StringComparison.Ordinal)) throw new InvalidDataException(entry.FullName);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, overwrite: true);
        }
        if (!File.Exists(Path.Combine(stage, Program))) throw new InvalidDataException(Program);
    }

    /// <summary>Copie stage sur le programme ; les anciens fichiers sont mis de côté (.twinpanel-old), puis effacés par <see cref="CleanUp"/>.</summary>
    public static void Apply(string stage, string target)
    {
        var undo = new Stack<Action>();
        try
        {
            var kept = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var source in Directory.EnumerateFiles(stage, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(stage, source);
                if (!IsProgramFile(relative.Replace('\\', '/'))) continue;
                kept.Add(relative);
                var file = Path.Combine(target, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                SetAside(file, undo);
                undo.Push(() => File.Delete(file));
                File.Copy(source, file);
            }
            // Bibliothèques abandonnées par la nouvelle version.
            var lib = Path.Combine(target, "lib");
            if (Directory.Exists(lib))
                foreach (var file in Directory.EnumerateFiles(lib, "*", SearchOption.AllDirectories).ToList())
                    if (!file.EndsWith(OldSuffix, StringComparison.Ordinal) && !kept.Contains(Path.GetRelativePath(target, file)))
                        SetAside(file, undo);
        }
        catch
        {
            while (undo.TryPop(out var action))
            {
                try { action(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            throw;
        }
    }

    private static void SetAside(string file, Stack<Action> undo)
    {
        if (!File.Exists(file)) return;
        var old = file + OldSuffix;
        File.Delete(old);
        File.Move(file, old);
        undo.Push(() => File.Move(old, file, overwrite: true));
    }

    /// <summary>Au démarrage suivant : restes de la mise à jour effacés (ce qui est encore occupé attendra la fois d'après).</summary>
    public static void CleanUp(string target)
    {
        try
        {
            var old = Directory.EnumerateFiles(target, "*" + OldSuffix).ToList();
            foreach (var dir in Folders.Select(f => Path.Combine(target, f)).Where(Directory.Exists))
                old.AddRange(Directory.EnumerateFiles(dir, "*" + OldSuffix, SearchOption.AllDirectories));
            foreach (var f in old) File.Delete(f);
            var stage = Path.Combine(target, StageName);
            if (Directory.Exists(stage)) Directory.Delete(stage, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
