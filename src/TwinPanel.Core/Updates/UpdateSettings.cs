// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TwinPanel.Core.Updates;

/// <summary>Stable : versions terminées. Preview : aussi les préversions (versions de test).</summary>
public enum UpdateChannel { Stable, Preview }

/// <summary>
/// Réglages des mises à jour (updates.json). À part de settings.json : ils sont propres à cette machine,
/// la synchronisation et la sauvegarde ne doivent pas les emporter (Windows et Linux n'ont pas les mêmes versions).
/// </summary>
public sealed class UpdateSettings
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    /// <summary>Vérifier tout seul ? null : pas encore demandé.</summary>
    public bool? AutoCheck { get; set; }
    public UpdateChannel Channel { get; set; } = UpdateChannel.Stable;
    public DateTime LastCheckUtc { get; set; }
    /// <summary>« Ignorer cette version ».</summary>
    public string Skipped { get; set; } = string.Empty;

    /// <summary>Une vérification par jour ; une date dans le futur (horloge changée) ne bloque pas.</summary>
    public bool IsDue(DateTime nowUtc) => nowUtc - LastCheckUtc >= TimeSpan.FromDays(1) || LastCheckUtc > nowUtc;

    public static string PathIn(string directory) => Path.Combine(directory, "updates.json");

    public static UpdateSettings Load(string directory)
    {
        try { return JsonSerializer.Deserialize<UpdateSettings>(File.ReadAllText(PathIn(directory)), Json) ?? new(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    public void Save(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(PathIn(directory), JsonSerializer.Serialize(this, Json));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
