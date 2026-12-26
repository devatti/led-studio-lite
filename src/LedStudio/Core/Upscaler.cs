using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using Windows.AI.MachineLearning;
using Windows.Foundation;
using Windows.Storage.Streams;
using WinRT;

namespace LedStudio.Core;

/// <summary>Modelli inclusi (Real-ESRGAN compatti, da <c>tools/make-models.py</c>).</summary>
public enum UpscaleModel { Photo, Clean, Art }

/// <summary>
/// Ricostruzione dei dettagli con una piccola rete generativa (GAN) tramite Windows ML, già incluso in Windows.
/// Funziona con qualsiasi scheda video DirectX 12 (NVIDIA, AMD, Intel, anche integrate); se manca o dà errore
/// passa al processore. L'immagine è elaborata a riquadri, così bastano poca memoria e schede lente.
/// </summary>
public static class Upscaler
{
    /// <summary>Lato del riquadro in ingresso, fisso nel modello.</summary>
    private const int Tile = 304;
    /// <summary>Bordo di contesto scartato, per non vedere le giunte tra i riquadri.</summary>
    private const int Pad = 24;
    private const int Core = Tile - 2 * Pad;
    private const int Scale = 4;

    /// <summary>Un'elaborazione alla volta: due insieme si contenderebbero la scheda video.</summary>
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static volatile bool _gpuFailed;

    /// <summary>
    /// Ingrandisce <paramref name="source"/> di <paramref name="factor"/> volte (1, 2 o 4). La rete lavora sempre
    /// a 4x; per 1 e 2 ogni riquadro viene subito ridotto con la media, senza tenere in memoria il 4x intero.
    /// </summary>
    /// <returns>Immagine e true se è stata usata la scheda video.</returns>
    public static async Task<(PixelImage Image, bool Gpu)> RunAsync(PixelImage source, UpscaleModel model, int factor,
        IProgress<double>? progress, CancellationToken cancel)
    {
        if (factor is not (1 or 2 or 4)) throw new ArgumentOutOfRangeException(nameof(factor));
        await Gate.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            if (!_gpuFailed)
            {
                foreach (var kind in new[] { LearningModelDeviceKind.DirectXHighPerformance, LearningModelDeviceKind.DirectX })
                {
                    try { return (await Task.Run(() => Run(source, model, factor, kind, progress, cancel), cancel).ConfigureAwait(false), true); }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex) { Log.Write($"Sfondo: {kind} non utilizzabile ({ex.Message.Trim()})"); }
                }
                _gpuFailed = true; // inutile ritentare a ogni immagine
            }
            return (await Task.Run(() => Run(source, model, factor, LearningModelDeviceKind.Cpu, progress, cancel), cancel).ConfigureAwait(false), false);
        }
        finally { Gate.Release(); }
    }

    private static PixelImage Run(PixelImage src, UpscaleModel model, int factor, LearningModelDeviceKind kind,
        IProgress<double>? progress, CancellationToken cancel)
    {
        using var learningModel = Load(model);
        using var session = new LearningModelSession(learningModel, new LearningModelDevice(kind));
        var dst = new PixelImage(src.Width * factor, src.Height * factor);
        var input = new float[3 * Tile * Tile];
        int cols = (src.Width + Core - 1) / Core, rows = (src.Height + Core - 1) / Core;
        progress?.Report(0);

        for (int row = 0; row < rows; row++)
        for (int col = 0; col < cols; col++)
        {
            cancel.ThrowIfCancellationRequested();
            int x0 = col * Core, y0 = row * Core;
            FillInput(src, x0 - Pad, y0 - Pad, input);

            using var tensor = TensorFloat.CreateFromArray(new long[] { 1, 3, Tile, Tile }, input);
            var binding = new LearningModelBinding(session);
            binding.Bind("input", tensor);
            var result = session.Evaluate(binding, "");
            if (!result.Succeeded) throw new InvalidOperationException($"errore 0x{result.ErrorStatus:X8}");
            using var output = (TensorFloat)result.Outputs["output"];
            CopyOutput(output, src, dst, x0, y0, factor);
            progress?.Report((row * cols + col + 1.0) / (rows * cols));
        }
        return dst;
    }

    private static LearningModel Load(UpscaleModel model)
    {
        string name = $"LedStudio.Assets.Models.{model.ToString().ToLowerInvariant()}.onnx";
        using var res = typeof(Upscaler).Assembly.GetManifestResourceStream(name) ?? throw new FileNotFoundException(name);
        using var mem = new MemoryStream();
        res.CopyTo(mem);
        using var ras = new InMemoryRandomAccessStream();
        ras.WriteAsync(mem.ToArray().AsBuffer()).AsTask().GetAwaiter().GetResult();
        ras.Seek(0);
        return LearningModel.LoadFromStream(RandomAccessStreamReference.CreateFromStream(ras));
    }

    /// <summary>Copia un riquadro come RGB 0..1 a piani; oltre i bordi l'immagine è riflessa.</summary>
    private static void FillInput(PixelImage src, int left, int top, float[] input)
    {
        const int plane = Tile * Tile;
        Parallel.For(0, Tile, y =>
        {
            int sy = Mirror(top + y, src.Height) * src.Width * 4;
            for (int x = 0; x < Tile; x++)
            {
                int s = sy + Mirror(left + x, src.Width) * 4, d = y * Tile + x;
                input[d] = src.Data[s + 2] / 255f;
                input[d + plane] = src.Data[s + 1] / 255f;
                input[d + 2 * plane] = src.Data[s] / 255f;
            }
        });
    }

    private static int Mirror(int i, int n)
    {
        if (n == 1) return 0;
        int period = 2 * n - 2;
        i = ((i % period) + period) % period;
        return i < n ? i : period - i;
    }

    private static unsafe void CopyOutput(TensorFloat output, PixelImage src, PixelImage dst, int x0, int y0, int factor)
    {
        const int outTile = Tile * Scale, plane = outTile * outTile;
        using var reference = output.CreateReference();
        reference.As<IMemoryBufferByteAccess>().GetBuffer(out byte* raw, out uint bytes);
        if (bytes < 3u * plane * sizeof(float)) throw new InvalidOperationException("uscita del modello incompleta");
        float* data = (float*)raw;

        int block = Scale / factor;
        float norm = 255f / (block * block);
        int w = Math.Min(Core, src.Width - x0) * factor, h = Math.Min(Core, src.Height - y0) * factor;
        int invalid = 0;
        Parallel.For(0, h, y =>
        {
            int d = ((y0 * factor + y) * dst.Width + x0 * factor) * 4;
            for (int x = 0; x < w; x++, d += 4)
            {
                float r = 0, g = 0, b = 0;
                for (int j = 0; j < block; j++)
                {
                    float* p = data + (Pad * Scale + y * block + j) * outTile + Pad * Scale + x * block;
                    for (int i = 0; i < block; i++, p++) { r += p[0]; g += p[plane]; b += p[2 * plane]; }
                }
                if (!float.IsFinite(r + g + b)) { Interlocked.Exchange(ref invalid, 1); return; }
                dst.Data[d] = PixelImage.ToByte(b * norm);
                dst.Data[d + 1] = PixelImage.ToByte(g * norm);
                dst.Data[d + 2] = PixelImage.ToByte(r * norm);
                dst.Data[d + 3] = 255;
            }
        });
        // driver vecchi o difettosi: meglio rifare tutto col processore che restituire macchie nere
        if (invalid != 0) throw new InvalidOperationException("valori non validi dal driver video");
    }

    [ComImport, Guid("5B0D3235-4DBA-4D44-865E-8F1D0E4FD04D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private unsafe interface IMemoryBufferByteAccess
    {
        void GetBuffer(out byte* buffer, out uint capacity);
    }
}
