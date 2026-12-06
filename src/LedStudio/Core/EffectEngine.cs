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
    private readonly Dictionary<string, (Rgb[] Colors, long Tick)> _sent = new();
    private CancellationTokenSource? _cts;
    private double _audioRetryAt;

    public EffectEngine(DeviceManager devices, AppSettings settings)
    {
        _devices = devices;
        _settings = settings;
    }

    public double Time => AppClock.Now;

    /// <summary>In pausa non invia frame (es. mentre si prova l'effetto «a riposo»).</summary>
    public volatile bool Paused;

    /// <summary>Analisi audio per gli effetti musicali: attiva solo quando l'effetto corrente la usa.</summary>
    public AudioAnalyzer Audio { get; } = new();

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
                if (Paused) continue;
                double t = Time;
                bool music = Effects.Info(_settings.Effect).IsMusic;
                if (!music && Audio.IsRunning) Audio.Stop();
                if (music && !Audio.IsRunning && t >= _audioRetryAt)
                {
                    Audio.Start();
                    if (!Audio.IsRunning) _audioRetryAt = t + 5; // nessuna uscita audio: riprova fra 5 s
                }
                var audio = music ? Audio.Current : AudioFrame.Silent;
                long now = Environment.TickCount64;
                var tasks = new List<Task>();
                foreach (var d in _devices.Devices)
                {
                    if (d.LedCount <= 0 || _settings.IsDisabled(d.Id) || !d.IsAvailable) continue;
                    var buf = new Rgb[d.LedCount];
                    Effects.Render(_settings, t, buf, audio, d.Layout);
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

    public void Dispose()
    {
        Stop();
        Audio.Dispose();
    }
}
