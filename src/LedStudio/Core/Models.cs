using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace LedStudio.Core;

/// <summary>Colore RGB a 8 bit per canale.</summary>
public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static readonly Rgb Black = new(0, 0, 0);
    public static readonly Rgb White = new(255, 255, 255);

    public static Rgb FromHsv(double h, double s, double v)
    {
        h = ((h % 360) + 360) % 360;
        double c = v * s, x = c * (1 - Math.Abs((h / 60) % 2 - 1)), m = v - c;
        (double r, double g, double b) = (int)(h / 60) switch
        {
            0 => (c, x, 0d), 1 => (x, c, 0d), 2 => (0d, c, x),
            3 => (0d, x, c), 4 => (x, 0d, c), _ => (c, 0d, x)
        };
        return new((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }

    public Rgb Scale(double f)
    {
        f = Math.Clamp(f, 0, 1);
        return new((byte)Math.Round(R * f), (byte)Math.Round(G * f), (byte)Math.Round(B * f));
    }

    public static Rgb Lerp(Rgb a, Rgb b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return new((byte)Math.Round(a.R + (b.R - a.R) * t), (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t));
    }

    public (double H, double S, double V) ToHsv()
    {
        double r = R / 255.0, g = G / 255.0, b = B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        double h = 0;
        if (d > 0)
        {
            if (max == r) h = 60 * (((g - b) / d) % 6);
            else if (max == g) h = 60 * ((b - r) / d + 2);
            else h = 60 * ((r - g) / d + 4);
        }
        if (h < 0) h += 360;
        return (h, max == 0 ? 0 : d / max, max);
    }

    public string ToHex() => $"#{R:X2}{G:X2}{B:X2}";

    public static bool TryParseHex(string? s, out Rgb rgb)
    {
        rgb = Black;
        if (string.IsNullOrWhiteSpace(s)) return false;
        s = s.Trim().TrimStart('#');
        if (s.Length != 6) return false;
        try
        {
            rgb = new(Convert.ToByte(s[..2], 16), Convert.ToByte(s.Substring(2, 2), 16), Convert.ToByte(s.Substring(4, 2), 16));
            return true;
        }
        catch { return false; }
    }
}

/// <summary>Effetti disponibili. Aggiungere solo in fondo: i nomi sono salvati nelle impostazioni e nei preset.</summary>
public enum EffectKind
{
    Static, Breathing, ColorCycle, Rainbow, Wave, Off,
    Gradient, Strobe, Alternate, Scanner, Meteor, Twinkle, Fire, Aurora, RainbowBreathing,
    MusicPulse, MusicSpectrum, MusicVu, MusicBeatColor, MusicRainbow,
    Police, TheaterChase, DualComet, Plasma, Lava, MatrixRain, Heartbeat, Candle, Storm, Confetti,
    Sparkle, Ripple, BouncingBalls, Blocks,
    VuHorizontal, VuVertical, VuCenter, VuStereo, VuColor, Equalizer,
    SpectrumMirror, BassMidTreble, BeatFlash, MusicFire, BeatRipple, MusicConfetti,
    Ocean, Fireworks, Snow, Rain, Kaleidoscope, Spiral, Fireflies, Sunset, DualBreathing, Radar,
    Neon, ColorWipe, Galaxy, Glitch, Ice, Christmas, Tricolore, Tunnel, Mosaic, Pastel,
    BeatStrobe, BassCenter, MusicHue, TrebleSparkle, BeatChase, MusicPlasma,
    VuRainbow, VuRadial, EqualizerMirror
}

/// <summary>Posizione di un LED, 0..1: X da sinistra a destra, Y dall'alto in basso.</summary>
public readonly record struct LedPos(float X, float Y);

/// <summary>Disposizione dei LED di un dispositivo; <see cref="Is2D"/> se viene da una matrice reale (tastiere).</summary>
public sealed record LedLayout(LedPos[] Positions, bool Is2D)
{
    /// <summary>Disposizione lineare: lungo la striscia X cresce e Y sale (riempire «dal basso» = lungo la striscia).</summary>
    public static LedLayout Linear(int n)
    {
        var p = new LedPos[n];
        for (int i = 0; i < n; i++)
        {
            float x = n == 1 ? 0.5f : (float)i / (n - 1);
            p[i] = new LedPos(x, 1 - x);
        }
        return new LedLayout(p, false);
    }
}

/// <summary>Un dispositivo LED controllabile da LED Studio Lite.</summary>
public interface ILightDevice
{
    /// <summary>Disposizione dei LED; null = lineare.</summary>
    LedLayout? Layout => null;

    string Id { get; }
    string Name { get; }
    string Kind { get; }
    string Backend { get; }
    int LedCount { get; }
    bool IsAvailable { get; }
    Task SetColorsAsync(Rgb[] colors);
}

/// <summary>Hardware individuato sul sistema (anche se non direttamente controllabile).</summary>
public sealed record DetectedHardware(string Category, string Name, string Vendor, string Note);

/// <summary>Uscita di un controller con numero di LED configurabile (header ARGB, canale ventole...).</summary>
public sealed record ZoneInfo(int Index, string Name, int Min, int Max, int Count);

/// <summary>Dispositivo con uscite il cui numero di LED va indicato dall'utente.</summary>
public interface IZoneConfigurable
{
    IReadOnlyList<ZoneInfo> ConfigurableZones { get; }
}

/// <summary>Preset di LED per ventole e strisce comuni.</summary>
public sealed record LedPreset(string Id, string Label, int LedsPerUnit)
{
    public override string ToString() => Label;

    public static readonly LedPreset[] All =
    {
        new("custom", "LED personalizzati", 1),
        new("corsair-ll", "Corsair LL120 / LL140 (16 LED)", 16),
        new("corsair-ql", "Corsair QL120 / QL140 (34 LED)", 34),
        new("corsair-sp-elite", "Corsair SP RGB Elite (8 LED)", 8),
        new("corsair-hd", "Corsair HD120 RGB (12 LED)", 12),
        new("corsair-ml", "Corsair ML RGB / ML PRO RGB (4 LED)", 4),
        new("corsair-strip", "Corsair striscia Lighting Node (10 LED)", 10),
    };
}
