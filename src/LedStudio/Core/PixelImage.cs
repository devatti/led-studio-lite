using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LedStudio.Core;

/// <summary>Immagine in memoria, 4 byte per pixel (B, G, R, 255), senza legami con i thread di WPF.</summary>
public sealed class PixelImage
{
    public int Width { get; }
    public int Height { get; }
    public byte[] Data { get; }

    public PixelImage(int width, int height)
    {
        Width = width;
        Height = height;
        Data = new byte[checked(width * height * 4)];
    }

    public static byte ToByte(float v) => v <= 0 ? (byte)0 : v >= 254.5f ? (byte)255 : (byte)(v + 0.5f);

    /// <summary>Legge un file immagine (JPG, PNG, BMP, WebP, HEIC… secondo i codec di Windows), con la rotazione EXIF.</summary>
    /// <param name="maxPixels">Oltre questa dimensione l'immagine viene ridotta, per contenere la memoria.</param>
    public static PixelImage Load(string path, double maxPixels = 40e6)
    {
        // in memoria, così il file non resta bloccato
        using var stream = new MemoryStream(File.ReadAllBytes(path));
        var frame = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);

        // la trasparenza diventa nera, come fa Windows con gli sfondi
        BitmapSource bmp = new FormatConvertedBitmap(frame, PixelFormats.Pbgra32, null, 0);
        var transform = new TransformGroup();
        switch (Orientation(frame))
        {
            case 2: transform.Children.Add(new ScaleTransform(-1, 1)); break;
            case 3: transform.Children.Add(new RotateTransform(180)); break;
            case 4: transform.Children.Add(new ScaleTransform(1, -1)); break;
            case 5: transform.Children.Add(new RotateTransform(90)); transform.Children.Add(new ScaleTransform(-1, 1)); break;
            case 6: transform.Children.Add(new RotateTransform(90)); break;
            case 7: transform.Children.Add(new RotateTransform(270)); transform.Children.Add(new ScaleTransform(-1, 1)); break;
            case 8: transform.Children.Add(new RotateTransform(270)); break;
        }
        double pixels = (double)bmp.PixelWidth * bmp.PixelHeight;
        if (pixels > maxPixels)
        {
            double k = Math.Sqrt(maxPixels / pixels);
            transform.Children.Add(new ScaleTransform(k, k));
        }
        if (transform.Children.Count > 0) bmp = new TransformedBitmap(bmp, transform);

        var img = new PixelImage(bmp.PixelWidth, bmp.PixelHeight);
        bmp.CopyPixels(img.Data, img.Width * 4, 0);
        for (int i = 3; i < img.Data.Length; i += 4) img.Data[i] = 255;
        return img;
    }

    private static int Orientation(BitmapFrame frame)
    {
        try
        {
            if (frame.Metadata is not BitmapMetadata m) return 1;
            foreach (var query in new[] { "/app1/ifd/{ushort=274}", "/ifd/{ushort=274}" })
                if (m.ContainsQuery(query) && m.GetQuery(query) is ushort o) return o;
        }
        catch { /* formato senza questi metadati */ }
        return 1;
    }

    public BitmapSource ToBitmap()
    {
        var bmp = BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Bgr32, null, Data, Width * 4);
        bmp.Freeze();
        return bmp;
    }

    /// <summary>Salva in PNG, o in JPEG di alta qualità se l'estensione è .jpg/.jpeg.</summary>
    public void Save(string path)
    {
        BitmapEncoder encoder = Path.GetExtension(path).ToLowerInvariant() is ".jpg" or ".jpeg"
            ? new JpegBitmapEncoder { QualityLevel = 95 }
            : new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(ToBitmap()));
        using var file = File.Create(path);
        encoder.Save(file);
    }

    /// <summary>Ritaglia un'area (anche frazionaria) e la porta alla dimensione voluta con filtro Lanczos.</summary>
    public PixelImage Resample(double left, double top, double width, double height, int dw, int dh)
    {
        if (left == 0 && top == 0 && width == Width && height == Height && dw == Width && dh == Height) return this;
        var (xStart, xWeights, xTaps) = Kernel(left, width, dw);
        var (yStart, yWeights, yTaps) = Kernel(top, height, dh);

        // prima in orizzontale, solo sulle righe che servono
        int firstRow = yStart[0], rows = yStart[dh - 1] + yTaps - firstRow;
        var tmp = new float[checked(rows * dw * 3)];
        Parallel.For(0, rows, r =>
        {
            int src = Math.Clamp(firstRow + r, 0, Height - 1) * Width;
            int d = r * dw * 3;
            for (int x = 0; x < dw; x++, d += 3)
            {
                float a = 0, b = 0, c = 0;
                for (int t = 0; t < xTaps; t++)
                {
                    float w = xWeights[x * xTaps + t];
                    int s = (src + Math.Clamp(xStart[x] + t, 0, Width - 1)) * 4;
                    a += w * Data[s]; b += w * Data[s + 1]; c += w * Data[s + 2];
                }
                tmp[d] = a; tmp[d + 1] = b; tmp[d + 2] = c;
            }
        });

        var dst = new PixelImage(dw, dh);
        Parallel.For(0, dh, () => new float[dw * 3], (y, _, acc) =>
        {
            Array.Clear(acc);
            for (int t = 0; t < yTaps; t++)
            {
                float w = yWeights[y * yTaps + t];
                if (w == 0) continue;
                int s = (yStart[y] + t - firstRow) * dw * 3;
                for (int i = 0; i < acc.Length; i++) acc[i] += w * tmp[s + i];
            }
            int d = y * dw * 4;
            for (int i = 0; i < acc.Length; i += 3, d += 4)
            {
                dst.Data[d] = ToByte(acc[i]);
                dst.Data[d + 1] = ToByte(acc[i + 1]);
                dst.Data[d + 2] = ToByte(acc[i + 2]);
                dst.Data[d + 3] = 255;
            }
            return acc;
        }, _ => { });
        return dst;
    }

    private static (int[] Start, float[] Weights, int Taps) Kernel(double offset, double length, int count)
    {
        double step = length / count, scale = Math.Max(1, step), radius = 3 * scale;
        int taps = (int)Math.Ceiling(radius) * 2 + 1;
        var start = new int[count];
        var weights = new float[count * taps];
        for (int i = 0; i < count; i++)
        {
            double center = offset + (i + 0.5) * step - 0.5;
            start[i] = (int)Math.Floor(center) - taps / 2;
            double sum = 0;
            for (int t = 0; t < taps; t++) sum += Lanczos((start[i] + t - center) / scale);
            for (int t = 0; t < taps; t++) weights[i * taps + t] = (float)(Lanczos((start[i] + t - center) / scale) / sum);
        }
        return (start, weights, taps);
    }

    private static double Lanczos(double x)
    {
        x = Math.Abs(x);
        if (x < 1e-8) return 1;
        if (x >= 3) return 0;
        double p = Math.PI * x;
        return 3 * Math.Sin(p) * Math.Sin(p / 3) / (p * p);
    }
}
