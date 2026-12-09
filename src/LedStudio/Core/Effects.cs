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
        new(EffectKind.DualBreathing, "Respiro doppio", EffectGroup.Animated, true, true, "Respiro che alterna il colore 1 e il colore 2"),
        new(EffectKind.ColorWipe, "Riempimento", EffectGroup.Animated, true, true, "Un colore riempie i LED, poi l'altro"),
        new(EffectKind.Ocean, "Oceano", EffectGroup.Animated, false, false, "Onde blu e turchesi con creste di schiuma"),
        new(EffectKind.Sunset, "Tramonto", EffectGroup.Animated, false, false, "Dal giallo all'arancio al viola, che ondeggia piano"),
        new(EffectKind.Fireworks, "Fuochi d'artificio", EffectGroup.Animated, false, false, "Esplosioni colorate che si allargano e svaniscono"),
        new(EffectKind.Snow, "Neve", EffectGroup.Animated, false, false, "Fiocchi bianchi che scendono lenti nella notte"),
        new(EffectKind.Rain, "Pioggia", EffectGroup.Animated, true, false, "Gocce del colore scelto che cadono veloci"),
        new(EffectKind.Fireflies, "Lucciole", EffectGroup.Animated, false, false, "Lucine che vagano e si accendono nel buio"),
        new(EffectKind.Galaxy, "Galassia", EffectGroup.Animated, false, false, "Nebulose viola e blu con stelle che brillano"),
        new(EffectKind.Ice, "Ghiaccio", EffectGroup.Animated, false, false, "Riflessi freddi bianchi e azzurri"),
        new(EffectKind.Kaleidoscope, "Caleidoscopio", EffectGroup.Animated, false, false, "Disegni colorati simmetrici che ruotano"),
        new(EffectKind.Spiral, "Spirale", EffectGroup.Animated, false, false, "Arcobaleno che gira attorno al centro"),
        new(EffectKind.Tunnel, "Tunnel", EffectGroup.Animated, false, false, "Anelli arcobaleno che escono dal centro"),
        new(EffectKind.Radar, "Radar", EffectGroup.Animated, true, false, "Un fascio che ruota lasciando una scia, con qualche bersaglio"),
        new(EffectKind.Neon, "Insegna al neon", EffectGroup.Animated, true, false, "Luce fissa che ogni tanto sfarfalla"),
        new(EffectKind.Glitch, "Glitch", EffectGroup.Animated, true, true, "Colore 1 disturbato da bande del colore 2"),
        new(EffectKind.Mosaic, "Mosaico", EffectGroup.Animated, false, false, "Ogni LED sfuma da un colore casuale all'altro"),
        new(EffectKind.Pastel, "Pastelli", EffectGroup.Animated, false, false, "Arcobaleno di tinte tenui che fluttua"),
        new(EffectKind.Christmas, "Natale", EffectGroup.Animated, false, false, "Rosso e verde che si scambiano, con scintille dorate"),
        new(EffectKind.Tricolore, "Tricolore", EffectGroup.Animated, false, false, "Verde, bianco e rosso: una bandiera che sventola"),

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
        new(EffectKind.BeatStrobe, "Stroboscopio a ritmo", EffectGroup.Music, true, false, "Lampo secco a ogni battito, raffiche quando la musica è forte"),
        new(EffectKind.BassCenter, "Bassi dal centro", EffectGroup.Music, true, true, "Un alone che si allarga dal centro coi bassi"),
        new(EffectKind.MusicHue, "Tonalità", EffectGroup.Music, false, false, "Il colore segue il suono: rosso coi bassi, viola con gli alti"),
        new(EffectKind.TrebleSparkle, "Scintille sugli alti", EffectGroup.Music, true, false, "Fondo che pulsa coi bassi e scintille bianche sugli alti"),
        new(EffectKind.BeatChase, "Inseguimento a ritmo", EffectGroup.Music, false, false, "Blocchi arcobaleno che avanzano di un passo a ogni battito"),
        new(EffectKind.MusicPlasma, "Plasma a ritmo", EffectGroup.Music, false, false, "Plasma psichedelico che corre e si illumina con la musica"),

        new(EffectKind.MusicVu, "VU meter", EffectGroup.Vu, false, false, "Barra che si riempie col volume lungo i LED"),
        new(EffectKind.VuHorizontal, "VU orizzontale", EffectGroup.Vu, false, false, "Si riempie da sinistra a destra, con indicatore di picco"),
        new(EffectKind.VuVertical, "VU verticale", EffectGroup.Vu, false, false, "Si riempie dal basso verso l'alto, con indicatore di picco"),
        new(EffectKind.VuCenter, "VU centrale", EffectGroup.Vu, false, false, "Si allarga dal centro verso i lati"),
        new(EffectKind.VuStereo, "VU stereo", EffectGroup.Vu, false, false, "Canale sinistro a sinistra, destro a destra"),
        new(EffectKind.VuColor, "VU a colori", EffectGroup.Vu, true, true, "Barra sfumata dal colore 1 al colore 2"),
        new(EffectKind.Equalizer, "Equalizzatore", EffectGroup.Vu, false, false, "Barre di frequenza: colonne sulla tastiera, segmenti sulle strisce"),
        new(EffectKind.EqualizerMirror, "Equalizzatore a specchio", EffectGroup.Vu, false, false, "Bassi al centro, barre che crescono verso l'alto e verso il basso"),
        new(EffectKind.VuRainbow, "VU arcobaleno", EffectGroup.Vu, false, false, "Barra del volume con tutti i colori dell'arcobaleno"),
        new(EffectKind.VuRadial, "VU circolare", EffectGroup.Vu, false, false, "Il volume si allarga in cerchio dal centro della tastiera"),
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
                o.Fill(Rgb.FromHsv(Math.Floor(cycle) * 67, 1, 1).Scale(0.03 + 0.97 * f * f)); // cambia colore quando è spento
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
                for (int i = 0; i < n; i++) o[i] = Rgb.FromHsv(PlasmaHue(pos[i], tt), 1, 1);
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

            // ---------- animati (terza serie) ----------

            case EffectKind.DualBreathing:
            {
                double cycle = t * hz * 0.6;
                double f = 0.5 - 0.5 * Math.Cos(2 * Math.PI * cycle);
                var col = ((long)Math.Floor(cycle) & 1) == 0 ? c1 : c2;   // cambia colore quando è spento
                o.Fill(col.Scale(0.03 + 0.97 * f * f));
                break;
            }

            case EffectKind.ColorWipe:
            {
                double ph = Frac(t * hz * 0.4);
                double p = Frac(ph * 2) * 1.2 - 0.1;
                bool second = ph >= 0.5;
                Rgb fill = second ? c2 : c1, old = second ? c1 : c2;
                for (int i = 0; i < n; i++)
                    o[i] = Rgb.Lerp(old, fill, Math.Clamp((p - pos[i].X) * res + 0.5, 0, 1));
                break;
            }

            case EffectKind.Ocean:
            {
                double tt = t * (0.15 + hz * 0.9);
                for (int i = 0; i < n; i++)
                {
                    double x = is2D ? pos[i].X * 5 : i / span * 5, y = is2D ? pos[i].Y * 2 : 0;
                    double w = Noise(x - tt, y + tt * 0.4) * 0.6 + Noise(x * 2.3 + 11, y * 2 - tt * 1.5) * 0.4;
                    var water = Rgb.Lerp(new Rgb(0, 15, 90), new Rgb(0, 150, 180), w);
                    double foam = Math.Clamp((w - 0.66) * 4, 0, 1);
                    o[i] = Rgb.Lerp(water, new Rgb(190, 240, 255), foam * foam);
                }
                break;
            }

            case EffectKind.Sunset:
            {
                double sway = 0.12 * Math.Sin(2 * Math.PI * t * hz * 0.15);
                for (int i = 0; i < n; i++)
                {
                    double x = is2D ? pos[i].X * 3 : i / span * 3;
                    double u = 1 - pos[i].Y + sway + 0.2 * (Noise(x, t * (0.1 + hz * 0.5)) - 0.5);
                    o[i] = Palette(SunsetStops, u);
                }
                break;
            }

            case EffectKind.Fireworks:
            {
                o.Fill(Rgb.Black);
                double dur = 1.8 / (0.4 + hz);
                double w = is2D ? 0.08 : Math.Max(0.04, 1.5 / n);
                for (int k = 0; k < 3; k++)
                {
                    double x = t / dur + k / 3.0;
                    int seed = (int)Math.Floor(x) * 3 + k;
                    double ph = Frac(x);
                    double cx = 0.15 + 0.7 * Hash(seed, 101), cy = 0.15 + 0.7 * Hash(seed, 102);
                    var col = Rgb.Lerp(Rgb.FromHsv(Hash(seed, 103) * 360, 0.9, 1), Rgb.White, Math.Max(0, 1 - ph * 8));
                    double r = (1 - (1 - ph) * (1 - ph)) * (0.25 + 0.3 * Hash(seed, 104));
                    double fade = Math.Pow(1 - ph, 1.6);
                    for (int i = 0; i < n; i++)
                    {
                        double dx = pos[i].X - cx, dy = (pos[i].Y - cy) * Aspect;
                        double d = is2D ? Math.Sqrt(dx * dx + dy * dy) : Math.Abs(dx);
                        double ring = Math.Exp(-Math.Pow((d - r) / w, 2)) * (0.6 + 0.4 * Hash(i + seed * 131, (int)(t * 20)));
                        double core = d < r ? 0.2 * (1 - d / r) : 0;
                        double v = (ring + core) * fade;
                        if (v > 0.004) o[i] = Max(o[i], col.Scale(v));
                    }
                }
                break;
            }

            case EffectKind.Snow:
            {
                for (int i = 0; i < n; i++)
                    o[i] = Rgb.Lerp(new Rgb(0, 3, 14), new Rgb(220, 235, 255), Falling(pos[i], is2D, n, t, 0.06 + hz * 0.35, 3, 0, 0.35));
                break;
            }

            case EffectKind.Rain:
            {
                Rgb bg = c1.Scale(0.04), drop = Rgb.Lerp(c1, Rgb.White, 0.25);
                for (int i = 0; i < n; i++)
                    o[i] = Rgb.Lerp(bg, drop, Falling(pos[i], is2D, n, t, 0.5 + hz * 2.2, 9, is2D ? 1.2 : 3, 0.6));
                break;
            }

            case EffectKind.Fireflies:
            {
                o.Fill(new Rgb(0, 5, 2));
                int count = is2D ? 7 : Math.Max(2, n / 8);
                double tt = t * (0.05 + hz * 0.35);
                double rad = is2D ? 0.09 : Math.Max(0.03, 1.4 / n);
                for (int k = 0; k < count; k++)
                {
                    double ph = Frac(t * (0.15 + hz * 0.5) * (0.6 + Hash(k, 61) * 0.8) + Hash(k, 62));
                    if (ph >= 0.5) continue;                                 // metà del tempo è spenta
                    double glow = Math.Pow(Math.Sin(ph * 2 * Math.PI), 2);
                    double fx = Math.Clamp((Noise(k * 13.7, tt + k) - 0.5) * 2.2 + 0.5, 0, 1);
                    double fy = Math.Clamp((Noise(k * 7.3 + 100, tt * 1.3 + k) - 0.5) * 2.2 + 0.5, 0, 1);
                    var col = Rgb.Lerp(new Rgb(150, 255, 20), new Rgb(255, 210, 40), Hash(k, 63));
                    for (int i = 0; i < n; i++)
                    {
                        double dx = pos[i].X - fx, dy = (pos[i].Y - fy) * Aspect;
                        double d = is2D ? Math.Sqrt(dx * dx + dy * dy) : Math.Abs(dx);
                        double v = glow * Math.Exp(-Math.Pow(d / rad, 2));
                        if (v > 0.004) o[i] = Max(o[i], col.Scale(v));
                    }
                }
                break;
            }

            case EffectKind.Galaxy:
            {
                double tt = t * (0.05 + hz * 0.4);
                for (int i = 0; i < n; i++)
                {
                    double x = is2D ? pos[i].X * 4 : i / span * 4, y = is2D ? pos[i].Y * 2 : 0;
                    double a = Noise(x + tt, y - tt * 0.6), b = Noise(x * 2 + 30, y * 2 + tt * 1.2);
                    var neb = Rgb.FromHsv(230 + 90 * a, 0.9, 0.08 + 0.5 * b * b);
                    double star = 0;
                    if (Hash(i, 41) < 0.15)
                        star = Math.Pow(Math.Sin(Frac(t * (0.2 + hz) * (0.5 + Hash(i, 42)) + Hash(i, 43)) * Math.PI), 6);
                    o[i] = Rgb.Lerp(neb, Rgb.White, star);
                }
                break;
            }

            case EffectKind.Ice:
            {
                double tt = t * (0.1 + hz * 0.8);
                for (int i = 0; i < n; i++)
                {
                    double x = is2D ? pos[i].X * 5 : i / span * 5, y = is2D ? pos[i].Y * 2 : 0;
                    double a = Noise(x - tt * 0.7, y + tt * 0.3), b = Noise(x * 2.7 + 70, y * 2 - tt);
                    var col = Rgb.FromHsv(185 + 25 * a, 0.25 + 0.6 * (1 - b), 0.35 + 0.65 * a);
                    double period = (0.8 + Hash(i, 71) * 2.5) / (0.3 + hz);
                    double ph = Frac(t / period + Hash(i, 72));
                    o[i] = Rgb.Lerp(col, Rgb.White, ph < 0.06 ? Math.Sin(ph / 0.06 * Math.PI) : 0);
                }
                break;
            }

            case EffectKind.Kaleidoscope:
            {
                double tt = t * (0.1 + hz * 0.8);
                for (int i = 0; i < n; i++)
                {
                    double r = Radius(pos[i], is2D);
                    double a = (is2D ? Angle(pos[i]) : r * 1.5) + tt * 0.15;
                    double m = Math.Abs(Frac(a * 6) - 0.5) * 2;                // 6 spicchi simmetrici
                    double v = 0.5 + 0.5 * Math.Sin(m * 4 + r * 7 - tt * 3);
                    o[i] = Rgb.FromHsv((m * 0.5 + r * 0.8 + tt * 0.2) * 360, 1, 0.25 + 0.75 * v);
                }
                break;
            }

            case EffectKind.Spiral:
            {
                double tt = t * hz * 0.5;
                for (int i = 0; i < n; i++)
                {
                    double a = is2D ? Angle(pos[i]) + Radius(pos[i], true) * 1.5 : pos[i].X;
                    double v = 0.55 + 0.45 * Math.Cos(2 * Math.PI * (a * 3 - tt * 2));
                    o[i] = Rgb.FromHsv((a - tt) * 360, 1, v);
                }
                break;
            }

            case EffectKind.Tunnel:
            {
                double tt = t * hz * 0.8;
                for (int i = 0; i < n; i++)
                {
                    double r = Radius(pos[i], is2D);
                    double z = r * 3 - tt;                                      // anelli che escono dal centro
                    double band = 0.5 + 0.5 * Math.Cos(2 * Math.PI * z);
                    o[i] = Rgb.FromHsv(z * 90, 1, (0.08 + 0.92 * band * band) * Math.Min(1, 0.3 + r * 3));
                }
                break;
            }

            case EffectKind.Radar:
            {
                double sweep = t * hz * 0.5;
                var blipCol = Rgb.Lerp(c1, Rgb.White, 0.6);
                for (int i = 0; i < n; i++)
                {
                    double a = is2D ? Angle(pos[i]) : pos[i].X;
                    double delta = Frac(sweep - a);                             // giri dal passaggio del fascio
                    int rev = (int)Math.Floor(sweep - a);
                    double blip = Hash(i, rev * 7 + 3) < 0.06 ? Math.Exp(-delta * 2) : 0;
                    o[i] = Max(c1.Scale(0.03 + 0.97 * Math.Exp(-delta * 7)), blipCol.Scale(blip));
                }
                break;
            }

            case EffectKind.Neon:
            {
                int k = (int)Math.Floor(t * (8 + speed * 20));
                int win = (int)Math.Floor(t / 1.5);
                double hum = 0.88 + 0.12 * Noise(t * 3, 5);
                for (int i = 0; i < n; i++)
                {
                    int b = (int)Math.Floor(pos[i].X * 2.999);                  // tre pezzi dell'insegna
                    bool bad = Hash(win * 3 + b, 81) < 0.25 + speed * 0.35;
                    double v = bad && Hash(k * 3 + b, 82) < 0.35 ? 0.08 + 0.35 * Hash(k * 3 + b, 83) : hum;
                    o[i] = c1.Scale(v);
                }
                break;
            }

            case EffectKind.Glitch:
            {
                int k = (int)Math.Floor(t * (3 + hz * 18));
                bool active = Hash(k, 91) < 0.3 + speed * 0.3;
                double a0 = Hash(k, 92), w0 = 0.05 + 0.3 * Hash(k, 93);
                double a1 = Hash(k, 94), w1 = 0.05 + 0.2 * Hash(k, 95);
                bool whiteBand = Hash(k, 96) < 0.5;
                for (int i = 0; i < n; i++)
                {
                    var col = c1;
                    if (active)
                    {
                        double u = pos[i].X, u2 = is2D ? pos[i].Y : pos[i].X;
                        if (u >= a0 && u < a0 + w0) col = c2;
                        else if (whiteBand && u2 >= a1 && u2 < a1 + w1) col = new Rgb(200, 200, 200);
                        if (Hash(i + k * 31, 98) < 0.05) col = Rgb.Black;
                    }
                    o[i] = col;
                }
                break;
            }

            case EffectKind.Mosaic:
            {
                double rate = 0.15 + hz * 1.2;
                for (int i = 0; i < n; i++)
                {
                    double x = t * rate * (0.7 + Hash(i, 111) * 0.6) + Hash(i, 112);
                    int k = (int)Math.Floor(x);
                    o[i] = Rgb.Lerp(Rgb.FromHsv(Hash(i, k) * 360, 1, 1), Rgb.FromHsv(Hash(i, k + 1) * 360, 1, 1), Smooth(x - k));
                }
                break;
            }

            case EffectKind.Pastel:
            {
                double tt = t * (0.05 + hz * 0.5);
                for (int i = 0; i < n; i++)
                {
                    double x = is2D ? pos[i].X * 2 : i / span * 2, y = is2D ? pos[i].Y : 0;
                    double hue = (x * 0.5 + tt) * 360 + 80 * (Noise(x * 2, tt * 2 + y * 2) - 0.5);
                    o[i] = Rgb.FromHsv(hue, 0.5, 1);
                }
                break;
            }

            case EffectKind.Christmas:
            {
                double mix = Math.Clamp(0.5 + 1.5 * Math.Cos(Math.PI * t * (0.1 + hz * 0.6)), 0, 1);
                Rgb red = new(255, 0, 10), green = new(0, 200, 30), gold = new(255, 170, 40);
                for (int i = 0; i < n; i++)
                {
                    int cell = is2D ? (int)Math.Round(pos[i].X * 20) + (int)Math.Round(pos[i].Y * 5) : i;
                    var col = (cell & 1) == 0 ? Rgb.Lerp(green, red, mix) : Rgb.Lerp(red, green, mix);
                    double period = (0.6 + Hash(i, 121) * 2) / (0.3 + hz * 1.2);
                    double ph = Frac(t / period + Hash(i, 122));
                    o[i] = Rgb.Lerp(col, gold, ph < 0.08 ? Math.Sin(ph / 0.08 * Math.PI) : 0);
                }
                break;
            }

            case EffectKind.Tricolore:
            {
                Rgb green = new(0, 200, 40), white = new(230, 230, 230), red = new(240, 0, 20);
                double e = 1.0 / Math.Max(res, 3);
                for (int i = 0; i < n; i++)
                {
                    double u = pos[i].X;
                    var col = Rgb.Lerp(green, white, Math.Clamp((u - 1 / 3.0) / e + 0.5, 0, 1));
                    col = Rgb.Lerp(col, red, Math.Clamp((u - 2 / 3.0) / e + 0.5, 0, 1));
                    double wave = Math.Sin(2 * Math.PI * (u * 1.5 - t * hz * 0.8) + (is2D ? pos[i].Y * 2 : 0));
                    o[i] = col.Scale(0.55 + 0.45 * (0.5 + 0.5 * wave));
                }
                break;
            }

            // ---------- musicali (terza serie) ----------

            case EffectKind.BeatStrobe:
            {
                double lvl = Math.Clamp(audio.Level * gain, 0, 1);
                double burst = lvl > 0.85 && Frac(t * 14) < 0.3 ? (lvl - 0.85) / 0.15 : 0;
                o.Fill(c1.Scale(Math.Max(audio.BeatEnvelope(t, 0.05), burst)));
                break;
            }

            case EffectKind.BassCenter:
            {
                double bass = Math.Clamp(audio.Bass * gain, 0, 1);
                double kick = audio.BeatEnvelope(t, 0.2);
                double radius = 0.08 + 0.92 * Math.Clamp(bass * 0.9 + kick * 0.25, 0, 1);
                double edge = is2D ? 8 : Math.Max(2, res / 2);
                double v = 0.5 + 0.5 * Math.Max(bass, kick);
                for (int i = 0; i < n; i++)
                {
                    double d = Radius(pos[i], is2D);
                    double lit = Math.Clamp((radius - d) * edge + 0.5, 0, 1);
                    o[i] = Rgb.Lerp(c1, c2, Math.Clamp(d / radius, 0, 1)).Scale(0.03 + 0.97 * lit * v);
                }
                break;
            }

            case EffectKind.MusicHue:
            {
                var bands = audio.Bands;
                double sum = 0, weighted = 0;
                for (int k = 0; k < bands.Length; k++) { double b = bands[k] * bands[k]; sum += b; weighted += b * k; }
                double cen = sum > 1e-6 ? weighted / sum / (bands.Length - 1) : 0;
                cen = Math.Clamp((cen - 0.5) * 1.6 + 0.5, 0, 1);
                double v = Math.Clamp(Math.Max(audio.Level * gain, audio.BeatEnvelope(t, 0.25) * 0.8), 0, 1);
                for (int i = 0; i < n; i++)
                    o[i] = Rgb.FromHsv(cen * 300 + (pos[i].X - 0.5) * 40, 1, 0.05 + 0.95 * v);
                break;
            }

            case EffectKind.TrebleSparkle:
            {
                double bass = Math.Clamp(audio.Bass * gain, 0, 1);
                double tre = Math.Clamp(audio.Treble * gain, 0, 1);
                var bg = c1.Scale(0.05 + 0.6 * bass * bass);
                double density = 0.02 + 0.5 * tre * tre;
                double slotT = t * 15;
                int slot = (int)Math.Floor(slotT);
                double decay = 1 - Frac(slotT);
                for (int i = 0; i < n; i++)
                    o[i] = Rgb.Lerp(bg, Rgb.White, Hash(i, slot + 5000) < density ? decay : 0);
                break;
            }

            case EffectKind.BeatChase:
            {
                double move = Math.Clamp((t - audio.LastBeat) / 0.12, 0, 1);
                double shift = audio.BeatCount - 1 + (1 - (1 - move) * (1 - move));   // un passo per battito, scivolato
                double segs = is2D ? 8 : Math.Max(3, n / 4.0);
                double v = 0.25 + 0.75 * Math.Clamp(Math.Max(audio.Level * gain, audio.BeatEnvelope(t, 0.2)), 0, 1);
                for (int i = 0; i < n; i++)
                {
                    double u = pos[i].X * segs - shift;
                    double f = Frac(u);
                    o[i] = Rgb.FromHsv(Math.Floor(u) * 47, 1, v * (f < 0.1 || f > 0.9 ? 0.15 : 1));
                }
                break;
            }

            case EffectKind.MusicPlasma:
            {
                double tt = audio.Flow * 2.5;
                double v = 0.12 + 0.88 * Math.Clamp(Math.Max(audio.Level * gain, audio.BeatEnvelope(t, 0.3)), 0, 1);
                for (int i = 0; i < n; i++) o[i] = Rgb.FromHsv(PlasmaHue(pos[i], tt), 1, v);
                break;
            }

            // ---------- VU (terza serie) ----------

            case EffectKind.VuRainbow:
            {
                double fill = Math.Clamp(audio.Vu * gain, 0, 1);
                double peak = Math.Clamp(audio.Peak * gain, 0, 1);
                for (int i = 0; i < n; i++)
                    o[i] = VuPixel(pos[i].X, fill, peak, res, Rgb.FromHsv(pos[i].X * 280, 1, 1));
                break;
            }

            case EffectKind.VuRadial:
            {
                double fill = Math.Clamp(audio.Vu * gain, 0, 1);
                double peak = Math.Clamp(audio.Peak * gain, 0, 1);
                double r = is2D ? 8 : res / 2;
                for (int i = 0; i < n; i++)
                {
                    double u = Radius(pos[i], is2D);
                    o[i] = VuPixel(u, fill, peak, r, VuRamp(u));
                }
                break;
            }

            case EffectKind.EqualizerMirror:
            {
                var bands = audio.Bands;
                const int segs = 8;
                for (int i = 0; i < n; i++)
                {
                    double bandPos, u, steps;
                    if (is2D)
                    {
                        // colonne: bassi al centro; barre che crescono dalla riga centrale in su e in giù
                        bandPos = Math.Min(1, Math.Abs(pos[i].X - 0.5) * 2);
                        u = Math.Min(1, Math.Abs(pos[i].Y - 0.5) * 2);
                        steps = 2.5;
                    }
                    else
                    {
                        double sx = pos[i].X * (segs - 0.001);
                        bandPos = Math.Abs(Math.Floor(sx) - (segs - 1) / 2.0) / ((segs - 1) / 2.0);
                        u = Math.Abs(Frac(sx) - 0.5) * 2;                    // ogni segmento si allarga dal suo centro
                        steps = Math.Max(1, n / (double)segs / 2);
                    }
                    double level = Math.Clamp(Band(bands, bandPos) * gain, 0, 1);
                    double lit = Math.Clamp((level - u) * steps + 0.5, 0, 1);
                    var col = Rgb.FromHsv(bandPos * 280, 1, 1);
                    o[i] = Rgb.Lerp(col.Scale(0.03), Rgb.Lerp(col, Rgb.White, u > 0.85 ? 0.35 : 0), lit);
                }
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

    private static double Smooth(double x)
    {
        x = Math.Clamp(x, 0, 1);
        return x * x * (3 - 2 * x);
    }

    /// <summary>Rapporto altezza/larghezza approssimato di una tastiera: per cerchi che sembrano cerchi.</summary>
    private const double Aspect = 0.45;

    /// <summary>Distanza dal centro 0..1 tenendo conto della forma della tastiera; sulle strisce dal centro della striscia.</summary>
    private static double Radius(LedPos p, bool is2D)
    {
        if (!is2D) return Math.Min(1, Math.Abs(p.X - 0.5) * 2);
        double dx = p.X - 0.5, dy = (p.Y - 0.5) * Aspect;
        return Math.Min(1, Math.Sqrt(dx * dx + dy * dy) / Math.Sqrt(0.25 + 0.25 * Aspect * Aspect));
    }

    /// <summary>Angolo attorno al centro, 0..1 (un giro).</summary>
    private static double Angle(LedPos p) => Frac(Math.Atan2((0.5 - p.Y) * Aspect, p.X - 0.5) / (2 * Math.PI));

    private static double PlasmaHue(LedPos p, double tt)
    {
        double x = p.X * 6, y = p.Y * 6;
        double v = Math.Sin(x + tt) + Math.Sin((x + y) * 0.7 - tt * 1.3) + Math.Sin(Math.Sqrt(x * x + y * y + 1) * 1.2 + tt * 0.7);
        return (v + 3) / 6 * 360 + tt * 15;
    }

    private static readonly Rgb[] SunsetStops = { new(255, 190, 60), new(255, 90, 10), new(200, 20, 80), new(60, 0, 90) };

    /// <summary>Colore lungo una scala di colori, <paramref name="u"/> 0..1.</summary>
    private static Rgb Palette(Rgb[] stops, double u)
    {
        u = Math.Clamp(u, 0, 1) * (stops.Length - 1);
        int k = Math.Min((int)u, stops.Length - 2);
        return Rgb.Lerp(stops[k], stops[k + 1], u - k);
    }

    /// <summary>
    /// Intensità 0..1 di particelle che cadono dall'alto in basso (sulle tastiere per colonne, sulle strisce lungo
    /// i LED). <paramref name="rate"/> = altezze al secondo, <paramref name="tailLeds"/> = scia in LED (0 = nessuna),
    /// <paramref name="density"/> = probabilità che a ogni passaggio la particella ci sia.
    /// </summary>
    private static double Falling(LedPos p, bool is2D, int n, double t, double rate, int seed, double tailLeds, double density)
    {
        int col = is2D ? (int)Math.Round(p.X * 40) : 0;
        int count = is2D ? 2 : Math.Max(2, n / 6);
        double rows = is2D ? 6 : Math.Max(n - 1, 1);
        double tailU = tailLeds / rows;
        double v = 0;
        for (int k = 0; k < count; k++)
        {
            double sp = rate * (0.6 + Hash(col * 7 + seed, k) * 0.8);
            double x = t * sp + Hash(col * 7 + seed, k + 50);
            if (Hash(col * 7 + seed + (int)Math.Floor(x) * 13, k + 90) > density) continue;
            double head = Frac(x) * (1.2 + tailU) - 0.1;
            double d = (head - p.Y) * rows;                       // LED dietro la testa
            double e = d <= 0 || tailLeds <= 0 ? Math.Exp(-d * d * 2.5) : Math.Exp(-d / tailLeds);
            if (e > v) v = e;
        }
        return v;
    }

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
