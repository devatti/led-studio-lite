using System;
using System.Linq;

namespace LedStudio.Core;

/// <summary>Effetto lasciato ai dispositivi quando LED Studio Lite non è in esecuzione.</summary>
public enum IdleEffect { Static, Breathing, Rainbow, Off }

/// <summary>Esito per un dispositivo: la modalità hardware usata (null se non ne ha una adatta).</summary>
public sealed record IdleSupport(string DeviceName, string? ModeName, bool Persists);

/// <summary>
/// Sceglie, fra le modalità hardware di un controller OpenRGB, quella che corrisponde all'effetto
/// «a riposo». Le modalità hardware le esegue il controller da solo, quindi restano anche ad app chiusa;
/// quelle con salvataggio automatico restano anche spegnendo il PC.
/// </summary>
public static class IdleLighting
{
    public static readonly (IdleEffect Effect, string Label)[] Choices =
    {
        (IdleEffect.Static, "Colore fisso"),
        (IdleEffect.Breathing, "Respiro"),
        (IdleEffect.Rainbow, "Arcobaleno"),
        (IdleEffect.Off, "Spenti"),
    };

    private static string[] Names(IdleEffect fx) => fx switch
    {
        IdleEffect.Static => new[] { "Static" },
        IdleEffect.Breathing => new[] { "Breathing", "Color Pulse", "Pulse" },
        IdleEffect.Rainbow => new[] { "Spectrum Cycle", "Rainbow Wave", "Rainbow", "Color Cycle", "Spectrum", "Color Wave", "Wave" },
        _ => new[] { "Off" },
    };

    /// <summary>
    /// Modalità da inviare con colori e velocità già impostati; <paramref name="perLed"/> dice se i colori
    /// vanno poi mandati LED per LED. Null se il dispositivo non ha una modalità adatta.
    /// </summary>
    public static OpenRgbMode? Pick(OpenRgbController c, IdleEffect fx, Rgb color, out bool perLed)
    {
        perLed = false;
        var mode = Find(c, fx);
        if (mode is null && fx == IdleEffect.Off)
        {
            // senza "Off" (es. Corsair) si usa un colore fisso nero
            mode = Find(c, IdleEffect.Static);
            color = new Rgb(0, 0, 0);
        }
        if (mode is null) return null;

        var colors = mode.Colors;
        if (mode.ColorMode == OpenRgbMode.ColorModeSpecific)
        {
            int n = (int)Math.Max(mode.ColorsMin, 1);
            if (mode.ColorsMax > 0) n = (int)Math.Min(n, mode.ColorsMax);
            colors = Enumerable.Repeat(color, n).ToArray();
        }
        else if (mode.ColorMode == OpenRgbMode.ColorModePerLed)
        {
            perLed = true;
        }

        uint speed = mode.Speed;
        if ((mode.Flags & OpenRgbMode.FlagHasSpeed) != 0)
            speed = (uint)(((long)mode.SpeedMin + mode.SpeedMax) / 2);
        // luminosità piena (min e max possono essere invertiti: il valore "più luminoso" è il max)
        uint bright = (mode.Flags & OpenRgbMode.FlagHasBrightness) != 0 ? mode.BrightnessMax : mode.Brightness;
        return mode with { Colors = colors, Speed = speed, Brightness = bright };
    }

    private static OpenRgbMode? Find(OpenRgbController c, IdleEffect fx)
    {
        foreach (var name in Names(fx))
        {
            var m = c.Modes.FirstOrDefault(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase));
            if (m is not null) return m;
        }
        return null;
    }
}
