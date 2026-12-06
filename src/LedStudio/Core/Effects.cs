using System;
using System.Linq;

namespace LedStudio.Core;

public enum EffectGroup { Base, Animated, Music, Vu }

/// <summary>Descrizione di un effetto per interfaccia e tray: nome, gruppo, colori usati.</summary>
public sealed record EffectInfo(EffectKind Kind, string Label, EffectGroup Group, bool UsesColor1, bool UsesColor2, string Description)
{
    public bool IsMusic => Group is EffectGroup.Music or EffectGroup.Vu;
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
        new(EffectKind.Police, "Sirena polizia", EffectGroup.Animated, false, false, "Lampeggianti rossi e blu"),
        new(EffectKind.Sparkle, "Scintillio", EffectGroup.Animated, true, false, "Colore di fondo con brillantini bianchi"),
        new(EffectKind.Confetti, "Coriandoli", EffectGroup.Animated, false, false, "Scintille di tutti i colori"),
        new(EffectKind.TheaterChase, "Inseguimento", EffectGroup.Animated, true, true, "Luci che corrono come un'insegna da teatro"),
        new(EffectKind.DualComet, "Doppia cometa", EffectGroup.Animated, true, true, "Due comete che si incrociano"),
        new(EffectKind.BouncingBalls, "Palline", EffectGroup.Animated, false, false, "Palline colorate che rimbalzano"),
        new(EffectKind.Ripple, "Onde concentriche", EffectGroup.Animated, true, true, "Anelli che si allargano dal centro"),
        new(EffectKind.Plasma, "Plasma", EffectGroup.Animated, false, false, "Colori psichedelici che si mescolano"),
        new(EffectKind.Lava, "Lava", EffectGroup.Animated, false, false, "Rossi e arancio densi e lenti"),
        new(EffectKind.MatrixRain, "Pioggia digitale", EffectGroup.Animated, false, false, "Gocce verdi che cadono"),
        new(EffectKind.Storm, "Temporale", EffectGroup.Animated, false, false, "Cielo scuro con fulmini improvvisi"),
        new(EffectKind.Candle, "Candela", EffectGroup.Animated, false, false, "Luce calda che tremola"),
        new(EffectKind.Heartbeat, "Battito cardiaco", EffectGroup.Animated, true, false, "Doppio battito come un cuore"),
        new(EffectKind.Blocks, "Blocchi", EffectGroup.Animated, false, false, "Blocchi di colore che cambiano a scatti"),

        new(EffectKind.MusicPulse, "Pulsazione", EffectGroup.Music, true, false, "Il colore si accende a ogni battito"),
        new(EffectKind.MusicBeatColor, "Colore a tempo", EffectGroup.Music, false, false, "Cambia colore a ogni battito"),
        new(EffectKind.MusicSpectrum, "Spettro", EffectGroup.Music, false, false, "Bassi, medi e alti distribuiti sui LED"),
        new(EffectKind.SpectrumMirror, "Spettro a specchio", EffectGroup.Music, false, false, "Bassi al centro, alti verso i lati"),
        new(EffectKind.BassMidTreble, "Bassi · medi · alti", EffectGroup.Music, false, false, "Tre zone: rosso i bassi, verde i medi, blu gli alti"),
        new(EffectKind.MusicRainbow, "Arcobaleno a ritmo", EffectGroup.Music, false, false, "Arcobaleno che accelera e pulsa con la musica"),
        new(EffectKind.BeatFlash, "Flash sul battito", EffectGroup.Music, true, false, "Lampo bianco a ogni colpo di cassa"),
        new(EffectKind.BeatRipple, "Onda sul battito", EffectGroup.Music, false, false, "Ogni battito fa partire un'onda dal centro"),
        new(EffectKind.MusicFire, "Fuoco a ritmo", EffectGroup.Music, false, false, "Fiamme che crescono col volume"),
        new(EffectKind.MusicConfetti, "Coriandoli a ritmo", EffectGroup.Music, false, false, "Più scintille quanto più la musica è forte"),

        new(EffectKind.MusicVu, "VU meter", EffectGroup.Vu, false, false, "Barra che si riempie col volume lungo i LED"),
        new(EffectKind.VuHorizontal, "VU orizzontale", EffectGroup.Vu, false, false, "Si riempie da sinistra a destra, con indicatore di picco"),
        new(EffectKind.VuVertical, "VU verticale", EffectGroup.Vu, false, false, "Si riempie dal basso verso l'alto, con indicatore di picco"),
        new(EffectKind.VuCenter, "VU centrale", EffectGroup.Vu, false, false, "Si allarga dal centro verso i lati"),
        new(EffectKind.VuStereo, "VU stereo", EffectGroup.Vu, false, false, "Canale sinistro a sinistra, destro a destra"),
        new(EffectKind.VuColor, "VU a colori", EffectGroup.Vu, true, true, "Barra sfumata dal colore 1 al colore 2"),
        new(EffectKind.Equalizer, "Equalizzatore", EffectGroup.Vu, false, false, "Barre di frequenza: colonne sulla tastiera, segmenti sulle strisce"),
    };

    public static EffectInfo Info(EffectKind kind) => All.FirstOrDefault(e => e.Kind == kind) ?? All[0];

    public static string GroupLabel(EffectGroup g) => g switch
    {
        EffectGroup.Base => "Base",
        EffectGroup.Animated => "Animati",
        EffectGroup.Vu => "VU meter",
        _ => "Musica"
    };

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, LedLayout> LinearCache = new();

    /// <summary>
    /// Calcola un frame dell'effetto corrente. <paramref name="layout"/> dà la posizione dei LED
    /// (tastiere a matrice); senza, i LED sono considerati in fila.
    /// </summary>
    public static void Render(AppSettings s, double t, Span<Rgb> o, AudioFrame audio, LedLayout? layout = null)
    {
        int n = o.Length;
        if (n == 0) return;
        if (layout is null || layout.Positions.Length != n) layout = LinearCache.GetOrAdd(n, LedLayout.Linear);
        var pos = layout.Positions;
        bool is2D = layout.Is2D;
        double res = is2D ? 22 : n; // passi della barra, per bordi sfumati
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
                    double bp = n == 1 ? 0 : (double)i / (n - 1) * (bands.Length - 1);
                    int b0 = (int)bp, b1 = Math.Min(b0 + 1, bands.Length - 1);
                    double v = bands[b0] + (bands[b1] - bands[b0]) * (bp - b0);
                    v = Math.Clamp(v * gain, 0, 1);
                    o[i] = Rgb.FromHsv(bp / (bands.Length - 1) * 270, 1, 1).Scale(v * v);
                }
                break;
            }

            case EffectKind.MusicVu:
            {
                double fill = Math.Clamp(audio.Vu * gain, 0, 1);
                double peak = Math.Clamp(audio.Peak * gain, 0, 1);
                for (int i = 0; i < n; i++)
                {
                    double u = n == 1 ? 0 : (double)i / (n - 1);
                    o[i] = VuPixel(u, fill, peak, n, VuRamp(u));
                }
                break;
            }

            // ---------- nuovi animati ----------

            case EffectKind.Police:
            {
                double ph = Frac(t * (0.5 + hz * 1.5));
                bool redTurn = ph < 0.5;
                double q = Frac(ph * 2);                       // due lampi per lato
                bool on = q < 0.16 || (q > 0.26 && q < 0.42);
                for (int i = 0; i < n; i++)
                {
                    bool left = pos[i].X < 0.5f || (n == 1);
                    o[i] = on && left == redTurn
                        ? (left ? new Rgb(255, 0, 0) : new Rgb(0, 40, 255))
                        : Rgb.Black;
                }
                break;
            }

            case EffectKind.Sparkle:
            {
                Rgb bg = c1.Scale(0.35);
                for (int i = 0; i < n; i++)
                {
                    double period = (0.5 + Hash(i, 11) * 1.8) / (0.4 + hz * 1.6);
                    double ph = Frac(t / period + Hash(i, 12));
                    double g = ph < 0.08 ? Math.Sin(ph / 0.08 * Math.PI) : 0;
                    o[i] = Rgb.Lerp(bg, Rgb.White, g);
                }
                break;
            }

            case EffectKind.Confetti:
            {
                for (int i = 0; i < n; i++)
                {
                    double period = (0.8 + Hash(i, 21) * 2.2) / (0.3 + hz * 1.5);
                    double x = t / period + Hash(i, 22);
                    double ph = Frac(x);
                    double v = ph < 0.35 ? Math.Sin(ph / 0.35 * Math.PI) : 0;
                    o[i] = Rgb.FromHsv(Hash(i, (int)Math.Floor(x)) * 360, 1, v);
                }
                break;
            }

            case EffectKind.TheaterChase:
            {
                int step = (int)Math.Floor(t * (2 + hz * 14));
                Rgb bg = c2.Scale(0.08);
                for (int i = 0; i < n; i++) o[i] = (i + step) % 3 == 0 ? c1 : bg;
                break;
            }

            case EffectKind.DualComet:
            {
                double tail = Math.Max(3, n * 0.3);
                double head = Frac(t * hz * 0.6) * (n + tail);
                for (int i = 0; i < n; i++)
                {
                    o[i] = Max(c1.Scale(CometTail(head - i, tail)), c2.Scale(CometTail(head - (n - 1 - i), tail)));
                }
                break;
            }

            case EffectKind.BouncingBalls:
            {
                o.Fill(Rgb.Black);
                double w = Math.Max(1.5 / Math.Max(n, 1), 0.07);
                for (int k = 0; k < 3; k++)
                {
                    double h = Math.Abs(Math.Sin(Math.PI * (t * (0.25 + hz) * (0.7 + 0.25 * k) + k * 0.37)));
                    var col = Rgb.FromHsv(k * 120 + t * 10, 1, 1);
                    for (int i = 0; i < n; i++)
                    {
                        double u = 1 - pos[i].Y;                // rimbalzano verso l'alto
                        double d = Math.Abs(u - h) / w;
                        if (d < 1) o[i] = Max(o[i], col.Scale((1 - d) * (1 - d)));
                    }
                }
                break;
            }

            case EffectKind.Ripple:
            {
                Rgb bg = c2.Scale(0.1);
                for (int i = 0; i < n; i++)
                {
                    double d = Dist(pos[i]);
                    double v = 0.5 + 0.5 * Math.Cos(2 * Math.PI * (d * 3 - t * hz * 1.2));
                    o[i] = Rgb.Lerp(bg, c1, v * v * v);
                }
                break;
            }

            case EffectKind.Plasma:
            {
                double tt = t * (0.3 + hz * 2);
                for (int i = 0; i < n; i++)
                {
                    double x = pos[i].X * 6, y = pos[i].Y * 6;
                    double v = Math.Sin(x + tt) + Math.Sin((x + y) * 0.7 - tt * 1.3)
                             + Math.Sin(Math.Sqrt(x * x + y * y + 1) * 1.2 + tt * 0.7);
                    o[i] = Rgb.FromHsv((v + 3) / 6 * 360 + tt * 15, 1, 1);
                }
                break;
            }

            case EffectKind.Lava:
            {
                double tt = t * (0.08 + hz * 0.5);
                for (int i = 0; i < n; i++)
                {
                    double h = Noise(pos[i].X * 4 + tt, pos[i].Y * 3 + tt * 0.7) * 0.7
                             + Noise(pos[i].X * 9 + 31, tt * 1.7) * 0.3;
                    h = Math.Clamp((h - 0.25) * 1.6, 0, 1);
                    o[i] = h < 0.6
                        ? Rgb.Lerp(new Rgb(50, 0, 0), new Rgb(255, 50, 0), h / 0.6)
                        : Rgb.Lerp(new Rgb(255, 50, 0), new Rgb(255, 190, 30), (h - 0.6) / 0.4);
                }
                break;
            }

            case EffectKind.MatrixRain:
            {
                double rate = 0.25 + hz * 1.2;
                double trail = is2D ? 0.6 : 0.35;
                for (int i = 0; i < n; i++)
                {
                    int col = is2D ? (int)Math.Round(pos[i].X * 40) : 0;
                    double y = pos[i].Y;
                    double v = 0, headV = 0;
                    for (int k = 0; k < 2; k++)
                    {
                        double head = Frac(t * rate * (0.6 + Hash(col, k) * 0.8) + Hash(col, k + 7)) * (1 + trail + 0.3) - 0.15;
                        double d = head - y;
                        if (d < 0 || d > trail) continue;
                        double dd = d * (is2D ? 6 : n);         // in LED
                        if (dd < 1) headV = Math.Max(headV, 1);
                        v = Math.Max(v, Math.Exp(-d / trail * 3.5));
                    }
                    o[i] = Rgb.Lerp(new Rgb(0, 255, 60).Scale(v), new Rgb(190, 255, 190), headV);
                }
                break;
            }

            case EffectKind.Storm:
            {
                double rate = 0.4 + hz * 1.8;                   // occasioni di fulmine al secondo
                double slot = t * rate;
                int k = (int)Math.Floor(slot);
                double ph = Frac(slot);
                double flash = 0;
                if (Hash(k, 3) < 0.4)
                    flash = ph < 0.06 ? 1 : ph > 0.1 && ph < 0.16 ? 0.7 : ph > 0.16 && ph < 0.5 ? Math.Exp(-(ph - 0.16) * 12) * 0.5 : 0;
                double cx = Hash(k, 5), width = 0.25 + Hash(k, 6) * 0.5;
                for (int i = 0; i < n; i++)
                {
                    double sky = 0.5 + 0.5 * Noise(pos[i].X * 3 + t * 0.2, pos[i].Y * 2 + 9);
                    var bg = new Rgb(0, (byte)(4 + 8 * sky), (byte)(18 + 30 * sky));
                    double near = Math.Max(0, 1 - Math.Abs(pos[i].X - cx) / width);
                    o[i] = Rgb.Lerp(bg, new Rgb(210, 220, 255), Math.Clamp(flash * (0.25 + 0.75 * near), 0, 1));
                }
                break;
            }

            case EffectKind.Candle:
            {
                for (int i = 0; i < n; i++)
                {
                    double f = Noise(i * 0.7, t * (2 + hz * 7)) * 0.65 + Noise(i * 1.3 + 50, t * (6 + hz * 12)) * 0.35;
                    double v = 0.35 + 0.65 * f;
                    o[i] = Rgb.Lerp(new Rgb(255, 80, 5), new Rgb(255, 165, 50), f).Scale(v);
                }
                break;
            }

            case EffectKind.Heartbeat:
            {
                double bpm = 45 + speed * 100;
                double ph = Frac(t * bpm / 60);
                double v = Math.Max(Gauss(ph, 0.05, 0.035), 0.65 * Gauss(ph, 0.3, 0.04));
                o.Fill(c1.Scale(0.05 + 0.95 * v));
                break;
            }

            case EffectKind.Blocks:
            {
                int step = (int)Math.Floor(t * (0.3 + hz * 4));
                for (int i = 0; i < n; i++)
                {
                    int b = (int)Math.Floor(pos[i].X * 7.999);
                    o[i] = Rgb.FromHsv(Hash(b, step) * 360, 1, 1);
                }
                break;
            }

            // ---------- nuovi musicali ----------

            case EffectKind.SpectrumMirror:
            {
                var bands = audio.Bands;
                for (int i = 0; i < n; i++)
                {
                    double u = Math.Min(1, Math.Abs(pos[i].X - 0.5) * 2);
                    double v = Math.Clamp(Band(bands, u) * gain, 0, 1);
                    o[i] = Rgb.FromHsv(u * 270, 1, 1).Scale(v * v);
                }
                break;
            }

            case EffectKind.BassMidTreble:
            {
                for (int i = 0; i < n; i++)
                {
                    double x = pos[i].X;
                    (Rgb c, double v) = x < 1 / 3.0 ? (new Rgb(255, 0, 30), audio.Bass)
                                      : x < 2 / 3.0 ? (new Rgb(0, 255, 60), audio.Mid)
                                      : (new Rgb(0, 80, 255), audio.Treble);
                    v = Math.Clamp(v * gain, 0, 1);
                    o[i] = c.Scale(0.04 + 0.96 * v * v);
                }
                break;
            }

            case EffectKind.BeatFlash:
            {
                double env = audio.BeatEnvelope(t, 0.12);
                var bg = c1.Scale(0.08 + 0.4 * Math.Clamp(audio.Level * gain, 0, 1));
                o.Fill(Rgb.Lerp(bg, Rgb.White, env));
                break;
            }

            case EffectKind.BeatRipple:
            {
                double age = t - audio.LastBeat;
                double r = age * (0.8 + speed * 1.6);
                double fade = Math.Exp(-age / 0.9);
                var col = Rgb.FromHsv(audio.BeatCount * 67, 1, 1);
                double glow = 0.06 * Math.Clamp(audio.Level * gain, 0, 1);
                for (int i = 0; i < n; i++)
                {
                    double d = Dist(pos[i]);
                    double ring = Math.Exp(-Math.Pow((d - r) / 0.09, 2)) * fade;
                    o[i] = col.Scale(Math.Clamp(ring + glow, 0, 1));
                }
                break;
            }

            case EffectKind.MusicFire:
            {
                double lvl = Math.Clamp(audio.Level * gain, 0, 1);
                double kick = audio.BeatEnvelope(t, 0.25) * 0.4;
                for (int i = 0; i < n; i++)
                {
                    double x = is2D ? pos[i].X * 10 : i * 0.45;
                    double h = Noise(x, t * 4) * 0.75 + Noise(x * 2.3 + 17, t * 9) * 0.35;
                    double height = is2D ? 0.35 + 0.9 * pos[i].Y : 1;   // sulla tastiera le fiamme salgono dal basso
                    h = Math.Clamp(h * h * 1.3 * (0.2 + 1.1 * lvl + kick) * height, 0, 1);
                    o[i] = h < 0.5
                        ? Rgb.Lerp(new Rgb(10, 0, 0), new Rgb(255, 40, 0), h * 2)
                        : Rgb.Lerp(new Rgb(255, 40, 0), new Rgb(255, 200, 60), (h - 0.5) * 2);
                }
                break;
            }

            case EffectKind.MusicConfetti:
            {
                double density = 0.01 + 0.45 * Math.Clamp(audio.Level * gain, 0, 1) + 0.3 * audio.BeatEnvelope(t, 0.15);
                double slotT = t * 10;
                int slot = (int)Math.Floor(slotT);
                double decay = 1 - Frac(slotT);
                for (int i = 0; i < n; i++)
                {
                    bool now = Hash(i, slot) < density, prev = Hash(i, slot - 1) < density * 0.7;
                    double v = now ? decay : prev ? decay * 0.3 : 0;
                    int s0 = now ? slot : slot - 1;
                    o[i] = Rgb.FromHsv(Hash(i, s0 + 977) * 360, 1, v);
                }
                break;
            }

            // ---------- VU meter ----------

            case EffectKind.VuHorizontal:
            case EffectKind.VuVertical:
            case EffectKind.VuCenter:
            {
                double fill = Math.Clamp(audio.Vu * gain, 0, 1);
                double peak = Math.Clamp(audio.Peak * gain, 0, 1);
                for (int i = 0; i < n; i++)
                {
                    double u = s.Effect switch
                    {
                        EffectKind.VuHorizontal => pos[i].X,
                        EffectKind.VuVertical => 1 - pos[i].Y,
                        _ => Math.Min(1, Math.Abs(pos[i].X - 0.5) * 2),
                    };
                    double r = s.Effect == EffectKind.VuCenter ? res / 2 : res;
                    o[i] = VuPixel(u, fill, peak, r, VuRamp(u));
                }
                break;
            }

            case EffectKind.VuStereo:
            {
                double fl = Math.Clamp(audio.Left * gain, 0, 1), fr = Math.Clamp(audio.Right * gain, 0, 1);
                double pl = Math.Clamp(audio.PeakLeft * gain, 0, 1), pr = Math.Clamp(audio.PeakRight * gain, 0, 1);
                for (int i = 0; i < n; i++)
                {
                    bool left = pos[i].X < 0.5f;
                    double u = Math.Min(1, Math.Abs(pos[i].X - 0.5) * 2);
                    o[i] = VuPixel(u, left ? fl : fr, left ? pl : pr, res / 2, VuRamp(u));
                }
                break;
            }

            case EffectKind.VuColor:
            {
                double fill = Math.Clamp(audio.Vu * gain, 0, 1);
                double peak = Math.Clamp(audio.Peak * gain, 0, 1);
                for (int i = 0; i < n; i++)
                {
                    double u = pos[i].X;
                    o[i] = VuPixel(u, fill, peak, res, Rgb.Lerp(c1, c2, u));
                }
                break;
            }

            case EffectKind.Equalizer:
            {
                var bands = audio.Bands;
                const int segs = 8;
                for (int i = 0; i < n; i++)
                {
                    // tastiera: colonna = frequenza, altezza = livello; striscia: 8 segmenti, ognuno un piccolo VU
                    double bandPos = is2D ? pos[i].X : Math.Floor(pos[i].X * (segs - 0.001)) / (segs - 1);
                    double level = Math.Clamp(Band(bands, bandPos) * gain, 0, 1);
                    double u = is2D ? 1 - pos[i].Y : Frac(pos[i].X * (segs - 0.001));
                    double steps = is2D ? 6 : Math.Max(2, n / (double)segs);
                    double lit = Math.Clamp((level - u) * steps + 0.5, 0, 1);
                    var col = Rgb.FromHsv(bandPos * 280, 1, 1);
                    o[i] = Rgb.Lerp(col.Scale(0.03), Rgb.Lerp(col, Rgb.White, u > 0.85 ? 0.35 : 0), lit);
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

    private static Rgb Max(Rgb a, Rgb b) => new(Math.Max(a.R, b.R), Math.Max(a.G, b.G), Math.Max(a.B, b.B));

    private static double Gauss(double x, double mu, double sigma) => Math.Exp(-Math.Pow((x - mu) / sigma, 2));

    /// <summary>Distanza dal centro, circa 0..1 (sulle strisce: dal centro della striscia).</summary>
    private static double Dist(LedPos p)
    {
        double dx = p.X - 0.5, dy = p.Y - 0.5;
        return Math.Sqrt(dx * dx + dy * dy) * Math.Sqrt(2);
    }

    /// <summary>Luminosità della scia di una cometa a distanza <paramref name="d"/> LED dietro la testa.</summary>
    private static double CometTail(double d, double tail) =>
        d < 0 ? 0 : d < 1 ? 1 : Math.Exp(-(d - 1) / (tail * 0.35));

    /// <summary>Valore delle bande interpolato in posizione 0..1.</summary>
    private static double Band(float[] bands, double u)
    {
        double p = Math.Clamp(u, 0, 1) * (bands.Length - 1);
        int b0 = (int)p, b1 = Math.Min(b0 + 1, bands.Length - 1);
        return bands[b0] + (bands[b1] - bands[b0]) * (p - b0);
    }

    /// <summary>Verde → giallo → rosso lungo la barra del VU.</summary>
    private static Rgb VuRamp(double u) => Rgb.FromHsv(120 * (1 - Math.Clamp(u, 0, 1)), 1, 1);

    /// <summary>
    /// Pixel di un VU meter alla posizione <paramref name="u"/> (0..1) della barra: acceso fino al livello,
    /// con bordo sfumato e una tacca bianca sul picco.
    /// </summary>
    private static Rgb VuPixel(double u, double fill, double peak, double res, Rgb color)
    {
        double lit = Math.Clamp((fill - u) * res + 0.5, 0, 1);
        var c = color.Scale(0.03 + 0.97 * lit);
        if (peak > 0.03 && Math.Abs(u - peak) * res < 0.6) c = Rgb.Lerp(c, Rgb.White, 0.85);
        return c;
    }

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
