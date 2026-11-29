// TwinPanel — © 2026 Georges Christophe (chrypox). Tous droits réservés.
// Licence TwinPanel 1.1 (gratuit, non commercial, sans modification) : voir le fichier LICENSE.
namespace TwinPanel.Core.Terminal;

/// <summary>Largeur du panneau des commandes : celle que l'utilisateur a choisie, gardée d'une fois à l'autre.</summary>
public static class TerminalCommandsWidth
{
    public const double Default = 290;
    public const double Min = 240;
    public const double MinTerminal = 340;

    /// <summary>Largeur à donner : celle qui est choisie, sans jamais écraser le terminal dans une petite fenêtre.</summary>
    public static double ToApply(double saved, double available)
    {
        if (!double.IsFinite(saved) || saved <= 0) saved = Default;
        return available <= 0 ? Math.Max(Min, saved) : Math.Clamp(saved, Min, Math.Max(Min, available - MinTerminal));
    }
}
