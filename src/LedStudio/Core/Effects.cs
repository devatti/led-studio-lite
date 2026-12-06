using System;
using System.Linq;

namespace LedStudio.Core;

public enum EffectGroup { Base, Animated, Music }

/// <summary>Descrizione di un effetto per interfaccia e tray: nome, gruppo, colori usati.</summary>
public sealed record EffectInfo(EffectKind Kind, string Label, EffectGroup Group, bool UsesColor1, bool UsesColor2, string Description)
{
    public bool IsMusic => Group == EffectGroup.Music;
}

/// <summary>
/// Catalogo e calcolo degli effetti. <see cref="Render"/> è puro (dipende solo da impostazioni, tempo e
/// audio): lo usano sia il motore per i dispositivi sia l'anteprima nella finestra. Gli effetti "casuali"
/// usano rumore deterministico, così non serve stato per LED.
/// </summary>
public static class Effects
{
    public static readonly EffectInfo[] All =
    {
        new(EffectKind.Static, "Statico", EffectGroup.Base, true, false, "Un colore fisso"),
        new(EffectKind.Gradient, "Sfumatura", EffectGroup.Base, true, true, "Sfumatura fissa fra due colori"),
        new(EffectKind.Breathing, "Respiro", EffectGroup.Base, true, false, "Il colore si accende e si spegne lentamente"),
        new(EffectKind.ColorCycle, "Ciclo colori", EffectGroup.Base, false, false, "Tutti i LED cambiano colore insieme"),
        new(EffectKind.Rainbow, "Arcobaleno", EffectGroup.Base, false, false, "Arcobaleno che scorre"),
        new(EffectKind.Off, "Spento", EffectGroup.Base, false, false, "LED spenti"),

        new(EffectKind.Wave, "Onda", EffectGroup.Animated, true, true, "Onda fra due colori"),
        new(EffectKind.RainbowBreathing, "Respiro arcobaleno", EffectGroup.Animated, false, false, "Respiro che cambia colore a ogni ciclo"),
        new(EffectKind.Scanner, "Scanner", EffectGroup.Animated, true, false, "Un punto luminoso che va avanti e indietro"),
        new(EffectKind.Meteor, "Meteora", EffectGroup.Animated, true, false, "Una scia che attraversa i LED"),
        new(EffectKind.Twinkle, "Stelle", EffectGroup.Animated, true, true, "Scintille casuali (colore 1) su fondo tenue (colore 2)"),
        new(EffectKind.Fire, "Fuoco", EffectGroup.Animated, false, false, "Fiamme tremolanti"),
        new(EffectKind.Aurora, "Aurora", EffectGroup.Animated, false, false, "Verdi, blu e viola che fluttuano"),
        new(EffectKind.Alternate, "Alternato", EffectGroup.Animated, true, true, "Due colori che si scambiano"),
        new(EffectKind.Strobe, "Stroboscopio", EffectGroup.Animated, true, false, "Lampi rapidi"),

        new(EffectKind.MusicPulse, "Pulsazione", EffectGroup.Music, true, false, "Il colore si accende a ogni battito"),
        new(EffectKind.MusicBeatColor, "Colore a tempo", EffectGroup.Music, false, false, "Cambia colore a ogni battito"),
        new(EffectKind.MusicSpectrum, "Spettro", EffectGroup.Music, false, false, "Bassi, medi e alti distribuiti sui LED"),
        new(EffectKind.MusicVu, "VU meter", EffectGroup.Music, false, false, "Barra che si riempie col volume"),
        new(EffectKind.MusicRainbow, "Arcobaleno a ritmo", EffectGroup.Music, false, false, "Arcobaleno che accelera e pulsa con la musica"),
    };

    public static EffectInfo Info(EffectKind kind) => All.FirstOrDefault(e => e.Kind == kind) ?? All[0];

    public static string GroupLabel(EffectGroup g) => g switch
    {
        EffectGroup.Base => "Base",
        EffectGroup.Animated => "Animati",
        _ => "Musica"
    };

    /// <summary>Calcola un frame dell'effetto corrente.</summary>
    public static void Render(AppSettings s, double t, Span<Rgb> o, AudioFrame audio)
    {
        int n = o.Length;
        if (n == 0) return;
        Rgb c1 = s.Primary, c2 = s.Secondary;
        double speed = Math.Clamp(s.Speed, 0, 1);
        double hz = 0.05 + speed * 0.95;           // cicli al secondo per gli effetti animati
        double gain = 0.5 + speed * 1.5;           // per gli effetti musicali la velocità fa da sensibilità
        double span = Math.Max(n, 12);

        switch (s.Effect)
        {
            case EffectKind.Static:
                o.Fill(c1);
                break;

            case EffectKind.Gradient:
                for (int i = 0; i < n; i++) o[i] = Rgb.Lerp(c1, c2, n == 1 ? 0 : (double)i / (n - 1));
                break;

            case EffectKind.Breathing:
            {
                double f = 0.5 - 0.5 * Math.Cos(2 * Math.PI * t * hz * 0.6);
                o.Fill(c1.Scale(0.03 + 0.97 * f * f));
                break;
            }

            case EffectKind.RainbowBreathing:
            {
                double cycle = t * hz * 0.6;
                double f = 0.5 - 0.5 * Math.Cos(2 * Math.PI * cycle);
                o.Fill(Rgb.FromHsv(Math.Floor(cycle + 0.5) * 67, 1, 1).Scale(0.03 + 0.97 * f * f));
                break;
            }

            case EffectKind.ColorCycle:
                o.Fill(Rgb.FromHsv(t * hz * 90, 1, 1));
                break;

            case EffectKind.Rainbow:
                for (int i = 0; i < n; i++) o[i] = Rgb.FromHsv(t * hz * 180 + i * 360.0 / span, 1, 1);
                break;

            case EffectKind.Wave:
                for (int i = 0; i < n; i++)
                    o[i] = Rgb.Lerp(c1, c2, 0.5 + 0.5 * Math.Sin(2 * Math.PI * (i / span - t * hz)));
                break;

            case EffectKind.Scanner:
            {
                double ph = Frac(t * hz * 0.5);
                double head = (ph < 0.5 ? ph * 2 : 2 - ph * 2) * (n - 1);
                double width = Math.Max(1.2, n * 0.08);
                for (int i = 0; i < n; i++)
                {
                    double d = Math.Abs(i - head) / width;
                    o[i] = c1.Scale(d >= 1 ? 0.02 : Math.Max(0.02, (1 - d) * (1 - d)));
                }
                break;
            }

            case EffectKind.Meteor:
            {
                double tail = Math.Max(3, n * 0.35);
                double head = Frac(t * hz * 0.6) * (n + tail);
                for (int i = 0; i < n; i++)
                {
                    double d = head - i;
                    double v = d < 0 ? 0 : d < 1 ? 1 : Math.Exp(-(d - 1) / (tail * 0.35));
                    if (d > 1) v *= 0.6 + 0.4 * Hash(i, (int)(t * 12)); // scia frastagliata
                    o[i] = c1.Scale(v);
                }
                break;
            }

            case EffectKind.Twinkle:
            {
                Rgb bg = c2.Scale(0.12);
                for (int i = 0; i < n; i++)
                {
                    double period = (1.2 + Hash(i, 1) * 2.8) / (0.3 + hz * 1.5);
                    double ph = Frac(t / period + Hash(i, 2));
                    double spark = ph < 0.25 ? Math.Sin(ph / 0.25 * Math.PI) : 0;
                    o[i] = Rgb.Lerp(bg, c1, spark);
                }
                break;
            }

            case EffectKind.Fire:
            {
                for (int i = 0; i < n; i++)
                {
                    double x = i * 0.45;
                    double h = Noise(x, t * (1.5 + hz * 6)) * 0.75 + Noise(x * 2.3 + 17, t * (3 + hz * 10)) * 0.35;
                    h = Math.Clamp(h * h * 1.3, 0, 1);
                    o[i] = h < 0.5
                        ? Rgb.Lerp(new Rgb(30, 0, 0), new Rgb(255, 40, 0), h * 2)
                        : Rgb.Lerp(new Rgb(255, 40, 0), new Rgb(255, 190, 40), (h - 0.5) * 2);
                }
                break;
            }

            case EffectKind.Aurora:
            {
                double tt = t * (0.1 + hz * 0.6);
                for (int i = 0; i < n; i++)
                {
                    double x = i / span * 3;
                    double hue = 120 + 170 * Noise(x + tt * 0.8, tt * 0.5 + 5);
                    double v = 0.25 + 0.75 * Noise(x * 1.7 + 40, tt * 1.3);
                    o[i] = Rgb.FromHsv(hue, 0.85, v);
                }
                break;
            }

            case EffectKind.Alternate:
            {
                bool swap = Frac(t * hz * 1.5) < 0.5;
                for (int i = 0; i < n; i++)
                {
                    bool first = n == 1 || i * 2 < n;
                    o[i] = first ^ swap ? c1 : c2;
                }
                break;
            }

            case EffectKind.Strobe:
            {
                double rate = 1 + speed * 14; // lampi al secondo
                o.Fill(Frac(t * rate) < 0.18 ? c1 : Rgb.Black);
                break;
            }

            case EffectKind.MusicPulse:
            {
                double v = Math.Max(audio.BeatEnvelope(t), audio.Level * 0.55 * gain);
                o.Fill(c1.Scale(0.04 + 0.96 * Math.Clamp(v, 0, 1)));
                break;
            }

            case EffectKind.MusicBeatColor:
            {
                double v = 0.2 + 0.8 * Math.Clamp(Math.Max(audio.BeatEnvelope(t, 0.3), audio.Level * 0.6 * gain), 0, 1);
                o.Fill(Rgb.FromHsv(audio.BeatCount * 67, 1, 1).Scale(v));
                break;
            }

            case EffectKind.MusicSpectrum:
            {
                var bands = audio.Bands;
                for (int i = 0; i < n; i++)
                {
                    double pos = n == 1 ? 0 : (double)i / (n - 1) * (bands.Length - 1);
                    int b0 = (int)pos, b1 = Math.Min(b0 + 1, bands.Length - 1);
                    double v = bands[b0] + (bands[b1] - bands[b0]) * (pos - b0);
                    v = Math.Clamp(v * gain, 0, 1);
                    o[i] = Rgb.FromHsv(pos / (bands.Length - 1) * 270, 1, 1).Scale(v * v);
                }
                break;
            }

            case EffectKind.MusicVu:
            {
                double fill = Math.Clamp(audio.Level * gain, 0, 1) * n;
                for (int i = 0; i < n; i++)
                {
                    double v = Math.Clamp(fill - i, 0, 1);
                    o[i] = Rgb.FromHsv(120 * (1 - (double)i / Math.Max(1, n - 1)), 1, 1).Scale(v);
                }
                break;
            }

            case EffectKind.MusicRainbow:
            {
                double v = 0.15 + 0.85 * Math.Clamp(Math.Max(audio.BeatEnvelope(t, 0.25), audio.Level * gain * 0.7), 0, 1);
                for (int i = 0; i < n; i++) o[i] = Rgb.FromHsv(audio.Flow * 120 + i * 360.0 / span, 1, v);
                break;
            }

            default:
                o.Fill(Rgb.Black);
                break;
        }

        double br = Math.Clamp(s.Brightness, 0, 1);
        if (br < 1) for (int i = 0; i < n; i++) o[i] = o[i].Scale(br);
    }

    private static double Frac(double x) => x - Math.Floor(x);

    /// <summary>Numero pseudo-casuale 0..1 deterministico per (a, b).</summary>
    private static double Hash(int a, int b)
    {
        unchecked
        {
            uint h = (uint)a * 374761393u + (uint)b * 668265263u;
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / (double)0x1000000;
        }
    }

    /// <summary>Rumore di valore 2D liscio, 0..1.</summary>
    private static double Noise(double x, double y)
    {
        int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
        double xf = x - xi, yf = y - yi;
        double u = xf * xf * (3 - 2 * xf), v = yf * yf * (3 - 2 * yf);
        double a = Hash(xi, yi), b = Hash(xi + 1, yi), c = Hash(xi, yi + 1), d = Hash(xi + 1, yi + 1);
        return (a + (b - a) * u) + ((c + (d - c) * u) - (a + (b - a) * u)) * v;
    }
}
