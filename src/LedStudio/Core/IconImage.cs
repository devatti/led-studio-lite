using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LedStudio.Core;

public enum IconTintStyle { Shade, Solid }

/// <summary>Icona quadrata con trasparenza (B, G, R, A non premoltiplicati): lettura dalla shell, tinta, file .ico.</summary>
public sealed class IconImage
{
    public int Size { get; }
    private readonly byte[] _data;
    /// <summary>Disegni che il programma fornisce apposta per le misure piccole: più leggibili di una riduzione.</summary>
    private Dictionary<int, IconImage> _small = new();

    private IconImage(int size, byte[] data)
    {
        Size = size;
        _data = data;
    }

    // ---------- Lettura ----------

    /// <summary>Icona da «file,indice» (indice negativo = id della risorsa), alla massima dimensione disponibile.</summary>
    public static IconImage? FromLocation(string path, int index)
    {
        path = Environment.ExpandEnvironmentVariables(path).Trim('"');
        if (SHDefExtractIcon(path, index, 0, out nint icon, 0, 256) != 0 || icon == 0) return null;
        try { return FromHandle(icon)?.WithSmall(path, index); }
        finally { DestroyIcon(icon); }
    }

    /// <summary>Icona di un programma: la più grande vera (non ingrandita) dalla shell, le piccole dal file.</summary>
    public static IconImage? FromProgram(string path) =>
        path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? FromShellItem(path)?.WithSmall(path, 0) : FromShellItem(path);

    private IconImage WithSmall(string path, int index)
    {
        foreach (int s in new[] { 16, 20, 24, 32, 40, 48 })
        {
            if (s >= Size || SHDefExtractIcon(path, index, 0, out nint icon, 0, (uint)s) != 0 || icon == 0) continue;
            try { if (FromHandle(icon) is { } small && small.Size == s) _small[s] = small; }
            finally { DestroyIcon(icon); }
        }
        return this;
    }

    /// <summary>Copia di un'icona già caricata, anche di un altro programma; la maniglia resta di chi la possiede.</summary>
    public static IconImage? FromHandle(nint icon)
    {
        BitmapSource source;
        try { source = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); }
        catch (Exception ex) when (ex is ArgumentException or COMException or Win32Exception) { return null; } // già distrutta
        var bmp = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        if (bmp.PixelWidth != bmp.PixelHeight) return null;
        var data = new byte[bmp.PixelWidth * bmp.PixelWidth * 4];
        bmp.CopyPixels(data, bmp.PixelWidth * 4, 0);
        return new IconImage(bmp.PixelWidth, data).Trim();
    }

    /// <summary>Crea un'icona di Windows (HICON) da distruggere con DestroyIcon; 0 se non riesce.</summary>
    public nint ToHandle(int size)
    {
        var img = Resize(size);
        var bytes = img.Bmp();
        return CreateIconFromResourceEx(bytes, bytes.Length, true, 0x00030000, img.Size, img.Size, 0);
    }

    /// <summary>Icona che la shell mostra per un file, un programma o un collegamento (anche ad app dello Store).</summary>
    public static IconImage? FromShellItem(string path)
    {
        const int size = 256;
        var iid = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(path, 0, ref iid, out var factory) != 0) return null;
        nint bitmap = 0;
        try
        {
            if (factory.GetImage(new SIZE { X = size, Y = size }, 0x4, out bitmap) != 0) return null; // solo icona, niente miniature
            var header = new BITMAPINFOHEADER { Size = 40, Width = size, Height = -size, Planes = 1, BitCount = 32 };
            var data = new byte[size * size * 4];
            nint dc = GetDC(0);
            try { if (GetDIBits(dc, bitmap, 0, size, data, ref header, 0) == 0) return null; }
            finally { ReleaseDC(0, dc); }
            for (int i = 0; i < data.Length; i += 4) // la shell dà colori premoltiplicati
            {
                int a = data[i + 3];
                if (a is 0 or 255) continue;
                for (int c = 0; c < 3; c++) data[i + c] = (byte)Math.Min(255, data[i + c] * 255 / a);
            }
            return new IconImage(size, data).Trim();
        }
        finally
        {
            if (bitmap != 0) DeleteObject(bitmap);
            Marshal.ReleaseComObject(factory);
        }
    }

    /// <summary>Le icone piccole arrivano al centro di un riquadro da 256, a volte con una cornice sottile: si tiene solo l'icona.</summary>
    private IconImage? Trim()
    {
        int min = Size, max = -1;
        int frame = Size >= 128 ? 10 : 0; // la cornice (arrotondata) non conta
        for (int y = frame; y < Size - frame; y++)
        for (int x = frame; x < Size - frame; x++)
            if (_data[(y * Size + x) * 4 + 3] > 0)
            {
                min = Math.Min(min, Math.Min(x, y));
                max = Math.Max(max, Math.Max(x, y));
            }
        if (max < 0) return null; // tutta trasparente
        int margin = Math.Min(min, Size - 1 - max), side = Size - 2 * margin;
        if (Size < 128 || side > 64) return this; // chi arriva davvero al bordo ha anche il centro pieno
        side = side <= 32 ? 32 : side <= 48 ? 48 : 64;
        int o = (Size - side) / 2;
        var data = new byte[side * side * 4];
        for (int y = 0; y < side; y++) Buffer.BlockCopy(_data, ((o + y) * Size + o) * 4, data, y * side * 4, side * 4);
        return new IconImage(side, data);
    }

    // ---------- Tinta ----------

    /// <summary>
    /// Porta l'icona sulla tonalità scelta conservando luci, ombre e trasparenza. «Shade» cambia solo la tinta dei
    /// colori (bianchi e grigi restano neutri), «Solid» ricolora tutto con un'unica tinta.
    /// </summary>
    public IconImage Tint(Rgb color, IconTintStyle style, double amount)
    {
        var (hue, sat, value) = color.ToHsv();
        double chosenLight = value * (1 - sat / 2), pivot = Math.Clamp(Luma(color), 0.25, 0.75);
        // i colori scuri o chiari spostano un po' anche la luminosità, senza perdere il disegno
        double gamma = Math.Clamp(Math.Log(Math.Clamp(chosenLight, 0.25, 0.75)) / Math.Log(0.5), 0.6, 1.6);
        var data = (byte[])_data.Clone();
        for (int i = 0; i < data.Length; i += 4)
        {
            if (data[i + 3] == 0) continue;
            var c = new Rgb(data[i + 2], data[i + 1], data[i]);
            Rgb t;
            if (style == IconTintStyle.Solid)
            {
                double l = Luma(c);
                t = l < pivot ? Rgb.Lerp(Rgb.Black, color, 0.12 + 0.88 * l / pivot) : Rgb.Lerp(color, Rgb.White, (l - pivot) / (1 - pivot) * 0.92);
            }
            else
            {
                var (_, s, v) = c.ToHsv();
                double light = v * (1 - s / 2);
                double chroma = light is <= 0 or >= 1 ? 0 : (v - light) / Math.Min(light, 1 - light); // saturazione HSL
                double mix = Math.Min(1, chroma * 2);                                              // i grigi non si spostano
                light += (Math.Pow(light, gamma) - light) * mix;
                chroma *= sat;
                double nv = light + chroma * Math.Min(light, 1 - light);
                t = Rgb.FromHsv(hue, nv <= 0 ? 0 : 2 * (1 - light / nv), nv);
            }
            if (style == IconTintStyle.Shade)
            {
                // un blu e un giallo hanno la stessa «luce» HSL ma non all'occhio: senza questo, colori diversi
                // diventerebbero la stessa macchia e le scritte sparirebbero
                double was = Luma(c), now = Luma(t);
                if (was < now) t = t.Scale(1 - 0.6 * (1 - was / now));
                else if (now < 1) t = Rgb.Lerp(t, Rgb.White, 0.25 * (was - now) / (1 - now));
            }
            t = Rgb.Lerp(c, t, amount);
            (data[i], data[i + 1], data[i + 2]) = (t.B, t.G, t.R);
        }
        return new IconImage(Size, data) { _small = _small.ToDictionary(s => s.Key, s => s.Value.Tint(color, style, amount)) };
    }

    private static double Luma(Rgb c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255;

    // ---------- Uscita ----------

    /// <summary>Riduce con la media pesata sulla trasparenza (niente bordi scuri).</summary>
    public IconImage Resize(int size)
    {
        if (size >= Size) return this;
        if (_small.TryGetValue(size, out var own)) return own;
        var data = new byte[size * size * 4];
        double k = (double)Size / size;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            double b = 0, g = 0, r = 0, a = 0, area = 0;
            for (int sy = (int)(y * k); sy < Math.Min(Size, (y + 1) * k); sy++)
            for (int sx = (int)(x * k); sx < Math.Min(Size, (x + 1) * k); sx++)
            {
                double w = (Math.Min(sy + 1, (y + 1) * k) - Math.Max(sy, y * k)) * (Math.Min(sx + 1, (x + 1) * k) - Math.Max(sx, x * k));
                int s = (sy * Size + sx) * 4;
                double wa = w * _data[s + 3];
                b += wa * _data[s]; g += wa * _data[s + 1]; r += wa * _data[s + 2];
                a += wa; area += w;
            }
            if (a <= 0) continue;
            int d = (y * size + x) * 4;
            data[d] = (byte)(b / a + 0.5);
            data[d + 1] = (byte)(g / a + 0.5);
            data[d + 2] = (byte)(r / a + 0.5);
            data[d + 3] = (byte)(a / area + 0.5);
        }
        return new IconImage(size, data);
    }

    /// <summary>Ingrandisce con interpolazione: senza la misura 256 Windows rimpicciolisce l'icona dentro una cornice.</summary>
    private IconImage Enlarge(int size)
    {
        var data = new byte[size * size * 4];
        double k = (double)Size / size;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            double fx = Math.Clamp((x + 0.5) * k - 0.5, 0, Size - 1), fy = Math.Clamp((y + 0.5) * k - 0.5, 0, Size - 1);
            int x0 = (int)fx, y0 = (int)fy, x1 = Math.Min(x0 + 1, Size - 1), y1 = Math.Min(y0 + 1, Size - 1);
            fx -= x0; fy -= y0;
            double b = 0, g = 0, r = 0, a = 0;
            void Add(int sx, int sy, double w)
            {
                int s = (sy * Size + sx) * 4;
                double wa = w * _data[s + 3];
                b += wa * _data[s]; g += wa * _data[s + 1]; r += wa * _data[s + 2]; a += wa;
            }
            Add(x0, y0, (1 - fx) * (1 - fy)); Add(x1, y0, fx * (1 - fy)); Add(x0, y1, (1 - fx) * fy); Add(x1, y1, fx * fy);
            if (a <= 0) continue;
            int d = (y * size + x) * 4;
            (data[d], data[d + 1], data[d + 2], data[d + 3]) = ((byte)(b / a + 0.5), (byte)(g / a + 0.5), (byte)(r / a + 0.5), (byte)(a + 0.5));
        }
        return new IconImage(size, data);
    }

    public BitmapSource ToBitmap()
    {
        var bmp = BitmapSource.Create(Size, Size, 96, 96, PixelFormats.Bgra32, null, _data, Size * 4);
        bmp.Freeze();
        return bmp;
    }

    /// <summary>File .ico con tutte le misure usate da Windows (PNG da 64 in su, BMP le altre).</summary>
    public void SaveIco(string path)
    {
        var images = new List<(int Size, byte[] Bytes)>();
        foreach (int s in new[] { 16, 20, 24, 32, 40, 48, 64, 96, 256 }.Where(s => s < Size).Append(Size).Append(256).Distinct())
        {
            var img = s > Size ? Enlarge(s) : Resize(s);
            images.Add((s, s >= 64 ? img.Png() : img.Bmp()));
        }
        using var w = new BinaryWriter(File.Create(path));
        w.Write((short)0); w.Write((short)1); w.Write((short)images.Count);
        int offset = 6 + 16 * images.Count;
        foreach (var (s, bytes) in images)
        {
            w.Write((byte)(s == 256 ? 0 : s)); w.Write((byte)(s == 256 ? 0 : s));
            w.Write((short)0); w.Write((short)1); w.Write((short)32);
            w.Write(bytes.Length); w.Write(offset);
            offset += bytes.Length;
        }
        foreach (var (_, bytes) in images) w.Write(bytes);
    }

    private byte[] Png()
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(ToBitmap()));
        using var m = new MemoryStream();
        enc.Save(m);
        return m.ToArray();
    }

    private byte[] Bmp()
    {
        int maskRow = (Size + 31) / 32 * 4;
        using var m = new MemoryStream();
        using var w = new BinaryWriter(m);
        w.Write(40); w.Write(Size); w.Write(Size * 2); // altezza doppia: colori + maschera
        w.Write((short)1); w.Write((short)32);
        w.Write(0); w.Write(Size * Size * 4 + maskRow * Size);
        w.Write(0); w.Write(0); w.Write(0); w.Write(0);
        for (int y = Size - 1; y >= 0; y--) w.Write(_data, y * Size * 4, Size * 4);
        for (int y = Size - 1; y >= 0; y--)
        {
            var row = new byte[maskRow];
            for (int x = 0; x < Size; x++) if (_data[(y * Size + x) * 4 + 3] == 0) row[x / 8] |= (byte)(0x80 >> (x % 8));
            w.Write(row);
        }
        return m.ToArray();
    }

    // ---------- Shell ----------

    [StructLayout(LayoutKind.Sequential)] private struct SIZE { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public int Size, Width, Height;
        public short Planes, BitCount;
        public int Compression, SizeImage, XPels, YPels, ClrUsed, ClrImportant;
        public int Color0, Color1, Color2; // spazio per la tabella che GetDIBits può scrivere
    }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(SIZE size, int flags, out nint bitmap);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHDefExtractIconW")]
    private static extern int SHDefExtractIcon(string file, int index, uint flags, out nint large, nint small, uint size);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(string path, nint bind, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(nint icon);
    [DllImport("user32.dll")] private static extern nint CreateIconFromResourceEx(byte[] bits, int size, bool icon, uint version, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint obj);
    [DllImport("gdi32.dll")] private static extern int GetDIBits(nint dc, nint bitmap, uint start, uint lines, byte[] bits, ref BITMAPINFOHEADER info, uint usage);
}
