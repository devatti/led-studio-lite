using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace LedStudio.Core;

/// <summary>
/// Calcola gli effetti a ~30 fps e li invia ai dispositivi abilitati, su un thread di background.
/// Un dispositivo riceve un frame solo se i colori cambiano (o ogni secondo, per riprendere il
/// controllo se un altro software lo ha sovrascritto).
/// </summary>
public sealed class EffectEngine : IDisposable
{
    private readonly DeviceManager _devices;
    private readonly AppSettings _settings;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Dictionary<string, (Rgb[] Colors, long Tick)> _sent = new();
    private CancellationTokenSource? _cts;

    public EffectEngine(DeviceManager devices, AppSettings settings)
    {
        _devices = devices;
        _settings = settings;
    }

    public double Time => _clock.Elapsed.TotalSeconds;

    public void Start()
    {
        if (_cts is not null) return;
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        _ = Task.Run(() => RunAsync(token));
    }

    public void Stop()
    {
        _cts?.Cancel();
        _cts = null;
    }

    /// <summary>Forza il rinvio dei colori a tutti i dispositivi al prossimo frame.</summary>
    public void Invalidate()
    {
        lock (_sent) _sent.Clear();
    }

    private async Task RunAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(33));
        try
        {
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                double t = Time;
                long now = Environment.TickCount64;
                var tasks = new List<Task>();
                foreach (var d in _devices.Devices)
                {
                    if (d.LedCount <= 0 || _settings.IsDisabled(d.Id) || !d.IsAvailable) continue;
                    var buf = new Rgb[d.LedCount];
                    Render(_settings, t, buf);
                    lock (_sent)
                    {
                        if (_sent.TryGetValue(d.Id, out var prev) && now - prev.Tick < 1000
                            && prev.Colors.AsSpan().SequenceEqual(buf)) continue;
                        _sent[d.Id] = (buf, now);
                    }
                    tasks.Add(SendAsync(d, buf));
                }
                if (tasks.Count > 0) await Task.WhenAll(tasks).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
    }

    private static async Task SendAsync(ILightDevice d, Rgb[] colors)
    {
        try { await d.SetColorsAsync(colors).ConfigureAwait(false); }
        catch { /* dispositivo scollegato: il DeviceManager lo ritroverà al prossimo controllo */ }
    }

    /// <summary>Calcola un frame dell'effetto corrente. Usato sia per i dispositivi sia per l'anteprima.</summary>
    public static void Render(AppSettings s, double t, Span<Rgb> o)
    {
        int n = o.Length;
        if (n == 0) return;
        Rgb c1 = s.Primary, c2 = s.Secondary;
        double hz = 0.05 + Math.Clamp(s.Speed, 0, 1) * 0.95; // cicli al secondo
        switch (s.Effect)
        {
            case EffectKind.Static:
                o.Fill(c1);
                break;
            case EffectKind.Breathing:
            {
                double f = 0.5 - 0.5 * Math.Cos(2 * Math.PI * t * hz * 0.6);
                o.Fill(c1.Scale(0.03 + 0.97 * f * f));
                break;
            }
            case EffectKind.ColorCycle:
                o.Fill(Rgb.FromHsv(t * hz * 90, 1, 1));
                break;
            case EffectKind.Rainbow:
            {
                double span = Math.Max(n, 12);
                for (int i = 0; i < n; i++) o[i] = Rgb.FromHsv(t * hz * 180 + i * 360.0 / span, 1, 1);
                break;
            }
            case EffectKind.Wave:
            {
                double span = Math.Max(n, 12);
                for (int i = 0; i < n; i++)
                    o[i] = Rgb.Lerp(c1, c2, 0.5 + 0.5 * Math.Sin(2 * Math.PI * (i / span - t * hz)));
                break;
            }
            default:
                o.Fill(Rgb.Black);
                break;
        }
        double br = Math.Clamp(s.Brightness, 0, 1);
        if (br < 1) for (int i = 0; i < n; i++) o[i] = o[i].Scale(br);
    }

    public void Dispose() => Stop();
}
