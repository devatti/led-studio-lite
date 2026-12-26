using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace LedStudio.Core;

public enum WallpaperStyle { None, Vivid, Cinema, Neon, Night, Vintage, Pastel, Noir, Duotone }

public enum WallpaperFit { Fill, BlurredBorders }

/// <summary>Scelte della pagina Sfondo, salvate nelle impostazioni. I cursori vanno da -1 a 1 o da 0 a 1.</summary>
public sealed record WallpaperOptions
{
    public bool Enhance { get; init; } = true;
    public UpscaleModel Model { get; init; } = UpscaleModel.Photo;
    /// <summary>Quanto pesa la ricostruzione rispetto all'ingrandimento normale.</summary>
    public double Strength { get; init; } = 1;
    public WallpaperFit Fit { get; init; } = WallpaperFit.Fill;
    /// <summary>Parte visibile quando l'immagine viene ritagliata: 0 = sinistra/alto, 1 = destra/basso.</summary>
    public double Position { get; init; } = 0.5;
    public WallpaperStyle Style { get; init; }
    public double StyleAmount { get; init; } = 1;
    public double Brightness { get; init; }
    public double Contrast { get; init; }
    public double Saturation { get; init; }
    public double Warmth { get; init; }
    public double Sharpness { get; init; }
    public double Blur { get; init; }
    public double Glow { get; init; }
    public double Vignette { get; init; }
    public double Grain { get; init; }
}

/// <summary>Elaborazione dello sfondo: adattamento allo schermo, stili e regolazioni. Funzioni pure.</summary>
public static class WallpaperProcessor
{
    public static readonly (WallpaperStyle Style, string Label, string Hint)[] Styles =
    {
        (WallpaperStyle.None, "Originale", "Nessuno stile"),
        (WallpaperStyle.Vivid, "Vivido", "Colori più pieni e contrasto"),
        (WallpaperStyle.Cinema, "Cinema", "Ombre verde acqua e luci calde"),
        (WallpaperStyle.Neon, "Neon", "Ombre viola e luci fredde, da setup gaming"),
        (WallpaperStyle.Night, "Notte", "Scuro e bluastro, riposa gli occhi"),
        (WallpaperStyle.Vintage, "Vintage", "Pellicola sbiadita dai toni caldi"),
        (WallpaperStyle.Pastel, "Pastello", "Chiaro e delicato"),
        (WallpaperStyle.Noir, "Noir", "Bianco e nero contrastato"),
        (WallpaperStyle.Duotone, "Colori LED", "Due tonalità: i colori 1 e 2 dei LED"),
    };

    /// <summary>Di quanto va ingrandita l'immagine per riempire lo schermo (oltre 1 sgrana).</summary>
    public static double RequiredScale(int sw, int sh, int tw, int th, WallpaperFit fit)
    {
        double x = (double)tw / sw, y = (double)th / sh;
        return fit == WallpaperFit.Fill ? Math.Max(x, y) : Math.Min(x, y);
    }

    /// <summary>
    /// Migliora l'immagine con la rete, fino alla risoluzione che serve allo schermo. Oltre 4x fa un secondo
    /// passaggio; se l'immagine è già abbastanza grande la rete la ripulisce soltanto, alla dimensione dello schermo.
    /// </summary>
    public static async Task<(PixelImage Image, bool Gpu)> EnhanceAsync(PixelImage source, UpscaleModel model, int tw, int th,
        WallpaperFit fit, IProgress<double>? progress, CancellationToken cancel)
    {
        double need = RequiredScale(source.Width, source.Height, tw, th, fit);
        var image = source;
        if (need < 1)
        {
            image = await Task.Run(() => source.Resample(0, 0, source.Width, source.Height,
                Math.Max(1, (int)Math.Ceiling(source.Width * need)), Math.Max(1, (int)Math.Ceiling(source.Height * need))), cancel).ConfigureAwait(false);
            need = 1;
        }
        bool twoPasses = need > 4.4, gpu = true;
        for (int pass = 0; pass < (twoPasses ? 2 : 1); pass++)
        {
            int factor = need > 2 ? 4 : need > 1.001 ? 2 : 1;
            // il secondo passaggio lavora su un'immagine 4 volte più larga: quasi tutto il tempo è lì
            double from = pass == 0 ? 0 : 0.1, size = !twoPasses ? 1 : pass == 0 ? 0.1 : 0.9;
            var part = progress is null ? null : new Relay(v => progress.Report(from + v * size));
            (image, bool g) = await Upscaler.RunAsync(image, model, factor, part, cancel).ConfigureAwait(false);
            gpu &= g;
            need /= factor;
        }
        return (image, gpu);
    }

    /// <summary>Inoltra subito l'avanzamento (Progress&lt;T&gt; lo accoderebbe, perdendo l'ordine).</summary>
    private sealed class Relay(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }

    /// <summary>Porta l'immagine alla dimensione esatta dello schermo.</summary>
    public static PixelImage Fit(PixelImage src, int tw, int th, WallpaperFit fit, double position)
    {
        double scale = RequiredScale(src.Width, src.Height, tw, th, WallpaperFit.Fill);
        double cw = Math.Min(src.Width, tw / scale), ch = Math.Min(src.Height, th / scale);
        double left = (src.Width - cw) * position, top = (src.Height - ch) * position;
        if (fit == WallpaperFit.Fill) return src.Resample(left, top, cw, ch, tw, th);

        double inside = RequiredScale(src.Width, src.Height, tw, th, fit);
        int w = Math.Clamp((int)Math.Round(src.Width * inside), 1, tw), h = Math.Clamp((int)Math.Round(src.Height * inside), 1, th);
        if (w >= tw - 1 && h >= th - 1) return src.Resample(left, top, cw, ch, tw, th);

        // sfondo: la stessa immagine, molto sfocata e un po' più scura (si calcola in piccolo)
        int bw = Math.Max(8, tw / 8), bh = Math.Max(8, th / 8);
        var small = ToFloat(src.Resample((src.Width - cw) / 2, (src.Height - ch) / 2, cw, ch, bw, bh));
        BoxBlur(small, bw, bh, bw / 40 + 1);
        for (int i = 0; i < small.Length; i++) small[i] *= 0.65f;
        var result = FromFloat(small, bw, bh).Resample(0, 0, bw, bh, tw, th);
        var front = src.Resample(0, 0, src.Width, src.Height, w, h);
        int x0 = (int)Math.Round((tw - w) * position), y0 = (int)Math.Round((th - h) * position);
        for (int y = 0; y < h; y++)
            Buffer.BlockCopy(front.Data, y * w * 4, result.Data, ((y0 + y) * tw + x0) * 4, w * 4);
        return result;
    }

    public static PixelImage Mix(PixelImage a, PixelImage b, double t)
    {
        if (t >= 0.999) return b;
        var r = new PixelImage(a.Width, a.Height);
        int k = (int)Math.Round(Math.Clamp(t, 0, 1) * 256);
        Parallel.For(0, a.Height, y =>
        {
            for (int i = y * a.Width * 4, end = i + a.Width * 4; i < end; i++)
                r.Data[i] = (byte)((a.Data[i] * (256 - k) + b.Data[i] * k + 128) >> 8);
        });
        return r;
    }

    /// <summary>Applica stile e regolazioni. <paramref name="c1"/> e <paramref name="c2"/> sono i colori dei LED.</summary>
    public static PixelImage Render(PixelImage src, WallpaperOptions o, Rgb c1, Rgb c2, CancellationToken cancel = default)
    {
        int w = src.Width, h = src.Height;
        bool plain = o.Style == WallpaperStyle.None && o.Brightness == 0 && o.Contrast == 0 && o.Saturation == 0 && o.Warmth == 0
            && o.Sharpness == 0 && o.Blur == 0 && o.Glow == 0 && o.Vignette == 0 && o.Grain == 0;
        if (plain) return src;

        var px = ToFloat(src);
        double unit = h / 1440.0; // i raggi seguono la risoluzione: stesso aspetto su ogni schermo
        if (o.Blur > 0) BoxBlur(px, w, h, (int)Math.Ceiling(o.Blur * o.Blur * 30 * unit));
        cancel.ThrowIfCancellationRequested();
        if (o.Sharpness > 0)
        {
            var soft = (float[])px.Clone();
            BoxBlur(soft, w, h, 1);
            float k = (float)o.Sharpness * 1.4f;
            Rows(w, h, i => px[i] += Math.Clamp((px[i] - soft[i]) * k, -40, 40)); // limite: niente aloni sui bordi netti
        }
        cancel.ThrowIfCancellationRequested();
        if (o.Glow > 0)
        {
            var light = (float[])px.Clone();
            Rows(w, h, i => light[i] = Math.Max(0, light[i] - 110) * 1.76f);
            BoxBlur(light, w, h, (int)Math.Ceiling(22 * unit));
            float k = (float)o.Glow * 0.8f;
            Rows(w, h, i => { float v = Math.Clamp(px[i], 0, 255); px[i] = 255 - (255 - v) * (255 - Math.Min(255, light[i] * k)) / 255; });
        }
        cancel.ThrowIfCancellationRequested();

        // Duotono: la tinta più scura alle ombre
        var (dark, bright) = Luma(c1.R, c1.G, c1.B) <= Luma(c2.R, c2.G, c2.B) ? (c1, c2) : (c2, c1);
        float exposure = (float)Math.Pow(2, o.Brightness * 1.2), contrast = (float)(o.Contrast >= 0 ? 1 + o.Contrast : 1 + o.Contrast * 0.7);
        float saturation = (float)(1 + o.Saturation), warm = (float)o.Warmth * 0.18f, style = (float)o.StyleAmount;
        float vignette = (float)o.Vignette, grain = (float)o.Grain * 22;

        var dst = new PixelImage(w, h);
        Parallel.For(0, h, y =>
        {
            float ny = (y + 0.5f) / h * 2 - 1;
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 3, d = (y * w + x) * 4;
                float b = Math.Clamp(px[i] / 255, 0, 1), g = Math.Clamp(px[i + 1] / 255, 0, 1), r = Math.Clamp(px[i + 2] / 255, 0, 1);

                if (o.Style != WallpaperStyle.None)
                {
                    var (sr, sg, sb) = ApplyStyle(o.Style, r, g, b, dark, bright);
                    r += (sr - r) * style; g += (sg - g) * style; b += (sb - b) * style;
                }
                r *= exposure * (1 + warm); g *= exposure; b *= exposure * (1 - warm);
                float l = Luma(r, g, b);
                r = l + (r - l) * saturation; g = l + (g - l) * saturation; b = l + (b - l) * saturation;
                r = (r - 0.5f) * contrast + 0.5f; g = (g - 0.5f) * contrast + 0.5f; b = (b - 0.5f) * contrast + 0.5f;

                if (vignette > 0)
                {
                    float nx = (x + 0.5f) / w * 2 - 1;
                    float v = 1 - vignette * 0.85f * Smooth(0.35f, 1.9f, nx * nx + ny * ny);
                    r *= v; g *= v; b *= v;
                }
                // un filo di rumore anche a grana zero: evita le bande nelle sfumature
                float n = (Noise(x, y) - 0.5f) * (1 + grain);
                dst.Data[d] = PixelImage.ToByte(b * 255 + n);
                dst.Data[d + 1] = PixelImage.ToByte(g * 255 + n);
                dst.Data[d + 2] = PixelImage.ToByte(r * 255 + n);
                dst.Data[d + 3] = 255;
            }
        });
        return dst;
    }

    private static (float R, float G, float B) ApplyStyle(WallpaperStyle style, float r, float g, float b, Rgb dark, Rgb bright)
    {
        float l = Luma(r, g, b);
        (float, float, float) Sat(float s) => (l + (r - l) * s, l + (g - l) * s, l + (b - l) * s);
        static float Curve(float v, float amount) { v = Math.Clamp(v, 0, 1); return v + (v * v * (3 - 2 * v) - v) * amount; }
        switch (style)
        {
            case WallpaperStyle.Vivid:
                (r, g, b) = Sat(1.35f);
                return (Curve(r, 0.55f), Curve(g, 0.55f), Curve(b, 0.55f));
            case WallpaperStyle.Cinema:
            {
                (r, g, b) = Sat(0.9f);
                float s = (1 - l) * (1 - l), h = l * l;
                return (Curve(r - 0.05f * s + 0.10f * h, 0.5f), Curve(g + 0.02f * s + 0.02f * h, 0.5f), Curve(b + 0.07f * s - 0.09f * h, 0.5f));
            }
            case WallpaperStyle.Neon:
            {
                (r, g, b) = Sat(1.3f);
                float s = (1 - l) * (1 - l), h = l * l;
                return (Curve(r + 0.09f * s - 0.10f * h, 0.7f), Curve(g - 0.03f * s + 0.03f * h, 0.7f), Curve(b + 0.17f * s + 0.10f * h, 0.7f));
            }
            case WallpaperStyle.Night:
                (r, g, b) = Sat(0.7f);
                return (r * 0.42f, g * 0.50f, b * 0.68f + 0.015f);
            case WallpaperStyle.Vintage:
                (r, g, b) = Sat(0.65f);
                return (0.07f + r * 0.93f, 0.05f + g * 0.86f, 0.07f + b * 0.70f);
            case WallpaperStyle.Pastel:
                (r, g, b) = Sat(0.75f);
                return (0.24f + r * 0.74f, 0.23f + g * 0.74f, 0.26f + b * 0.72f);
            case WallpaperStyle.Noir:
                l = Curve(Curve(l, 0.8f), 0.4f);
                return (l, l, l);
            case WallpaperStyle.Duotone:
            {
                // nero → tinta scura → tinta chiara → quasi bianco
                float t = Curve(l, 0.4f);
                float Mix3(byte a, byte c)
                {
                    float p = a / 255f * 0.75f, q = c / 255f;
                    return t < 0.4f ? p * t / 0.4f : t < 0.8f ? p + (q - p) * (t - 0.4f) / 0.4f : q + (0.95f - q) * (t - 0.8f) / 0.2f * 0.8f;
                }
                return (Mix3(dark.R, bright.R), Mix3(dark.G, bright.G), Mix3(dark.B, bright.B));
            }
            default: return (r, g, b);
        }
    }

    /// <summary>I due colori più caratteristici dell'immagine, resi pieni come servono ai LED.</summary>
    public static (Rgb First, Rgb Second) Palette(PixelImage src)
    {
        const int bins = 36;
        var weight = new double[bins];
        var sat = new double[bins];
        var sum = new double[bins];
        int step = Math.Max(1, (int)Math.Sqrt((double)src.Width * src.Height / 40000));
        for (int y = 0; y < src.Height; y += step)
        for (int x = 0; x < src.Width; x += step)
        {
            int i = (y * src.Width + x) * 4;
            var (h, s, v) = new Rgb(src.Data[i + 2], src.Data[i + 1], src.Data[i]).ToHsv();
            double k = s * s * v; // contano i colori vivi, non i grigi e i neri
            if (s < 0.15 || v < 0.12) continue;
            int bin = (int)(h / 360 * bins) % bins;
            weight[bin] += k;
            sat[bin] += k * s;
            sum[bin] += k * (h - (bin + 0.5) * 360 / bins);
        }
        // un colore che cade tra due fasce non deve perdere contro uno più raro
        double Score(int b) => weight[b] + 0.5 * (weight[(b + 1) % bins] + weight[(b + bins - 1) % bins]);
        Rgb ColorOf(int b) => Rgb.FromHsv((b + 0.5) * 360 / bins + sum[b] / weight[b], Math.Clamp(sat[b] / weight[b] * 1.35, 0.6, 1), 1);
        var order = Enumerable.Range(0, bins).Where(b => weight[b] > 0).OrderByDescending(Score).ToList();
        if (order.Count == 0) return (new Rgb(255, 200, 144), Rgb.White); // immagine in bianco e nero
        int first = order[0];
        int second = order.FirstOrDefault(b => Math.Min(Math.Abs(b - first), bins - Math.Abs(b - first)) >= 3 && Score(b) > Score(first) * 0.03, -1);
        var c1 = ColorOf(first);
        if (second >= 0) return (c1, ColorOf(second));
        var (hue, s1, _) = c1.ToHsv(); // una sola tinta: la seconda è vicina
        return (c1, Rgb.FromHsv(hue + 40, s1, 1));
    }

    // ---------- Utilità ----------

    private static float Luma(float r, float g, float b) => 0.2126f * r + 0.7152f * g + 0.0722f * b;

    private static float Smooth(float a, float b, float v)
    {
        v = Math.Clamp((v - a) / (b - a), 0, 1);
        return v * v * (3 - 2 * v);
    }

    private static float Noise(int x, int y)
    {
        uint h = (uint)x * 374761393u + (uint)y * 668265263u;
        h = (h ^ (h >> 13)) * 1274126177u;
        return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
    }

    private static void Rows(int w, int h, Action<int> perValue) =>
        Parallel.For(0, h, y => { for (int i = y * w * 3, end = i + w * 3; i < end; i++) perValue(i); });

    private static float[] ToFloat(PixelImage img)
    {
        var f = new float[img.Width * img.Height * 3];
        Parallel.For(0, img.Height, y =>
        {
            for (int x = 0, i = y * img.Width * 3, s = y * img.Width * 4; x < img.Width; x++, i += 3, s += 4)
            {
                f[i] = img.Data[s]; f[i + 1] = img.Data[s + 1]; f[i + 2] = img.Data[s + 2];
            }
        });
        return f;
    }

    private static PixelImage FromFloat(float[] f, int w, int h)
    {
        var img = new PixelImage(w, h);
        for (int i = 0, d = 0; i < f.Length; i += 3, d += 4)
        {
            img.Data[d] = PixelImage.ToByte(f[i]);
            img.Data[d + 1] = PixelImage.ToByte(f[i + 1]);
            img.Data[d + 2] = PixelImage.ToByte(f[i + 2]);
            img.Data[d + 3] = 255;
        }
        return img;
    }

    /// <summary>Tre medie mobili di fila: quasi una sfocatura gaussiana, con costo indipendente dal raggio.</summary>
    private static void BoxBlur(float[] px, int w, int h, int radius)
    {
        if (radius < 1) return;
        const int strip = 32; // colonne elaborate insieme, per non saltare in memoria a ogni pixel
        for (int pass = 0; pass < 3; pass++)
        {
            Parallel.For(0, h, () => new float[w * 3], (y, _, line) =>
            {
                Buffer.BlockCopy(px, y * w * 12, line, 0, w * 12);
                BlurLine(line, 0, px, y * w * 3, w, 3, 3, radius);
                return line;
            }, _ => { });
            Parallel.For(0, (w + strip - 1) / strip, () => new float[h * strip * 3], (s, _, block) =>
            {
                int x0 = s * strip, n = Math.Min(strip, w - x0) * 3;
                for (int y = 0; y < h; y++) Buffer.BlockCopy(px, (y * w + x0) * 12, block, y * n * 4, n * 4);
                BlurLine(block, 0, px, x0 * 3, h, n, w * 3, radius);
                return block;
            }, _ => { });
        }
    }

    /// <summary>Media mobile di <paramref name="channels"/> valori affiancati lungo <paramref name="count"/> posizioni.</summary>
    private static void BlurLine(float[] src, int so, float[] dst, int d0, int count, int channels, int dstStep, int radius)
    {
        var acc = new double[channels];
        double norm = 1.0 / (2 * radius + 1);
        for (int t = -radius; t <= radius; t++)
        {
            int s = so + Math.Clamp(t, 0, count - 1) * channels;
            for (int c = 0; c < channels; c++) acc[c] += src[s + c];
        }
        for (int i = 0; i < count; i++)
        {
            int d = d0 + i * dstStep;
            int add = so + Math.Min(i + radius + 1, count - 1) * channels, sub = so + Math.Max(i - radius, 0) * channels;
            for (int c = 0; c < channels; c++)
            {
                dst[d + c] = (float)(acc[c] * norm);
                acc[c] += src[add + c] - src[sub + c];
            }
        }
    }
}
