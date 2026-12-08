using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace LedStudio.Core;

/// <summary>Raccoglie i dispositivi di tutti i backend e li tiene aggiornati in background.</summary>
public sealed class DeviceManager : IDisposable
{
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private readonly CancellationTokenSource _cts = new();
    private volatile IReadOnlyList<ILightDevice> _devices = Array.Empty<ILightDevice>();

    public DeviceManager(AppSettings settings)
    {
        OpenRgb = new OpenRgbBackend(settings);
        DynamicLighting = new DynamicLightingBackend();
        Aura = new AsusAuraBackend(settings);
        AsusHid = new AsusKeyboardHid();
    }

    public OpenRgbBackend OpenRgb { get; }
    public AsusAuraBackend Aura { get; }
    public AsusKeyboardHid AsusHid { get; }
    public DynamicLightingBackend DynamicLighting { get; }
    public IReadOnlyList<ILightDevice> Devices => _devices;

    /// <summary>Sollevato (da un thread qualsiasi) quando la lista o lo stato dei backend cambia.</summary>
    public event Action? DevicesChanged;

    public async Task RefreshAsync()
    {
        await _refreshLock.WaitAsync();
        try
        {
            var list = new List<ILightDevice>();
            list.AddRange(await DynamicLighting.DiscoverAsync());
            var openRgb = await OpenRgb.DiscoverAsync();
            list.AddRange(openRgb);
            var aura = await Aura.DiscoverAsync();
            list.AddRange(aura);
            // tastiere ASUS via HID: non se le gestisce già OpenRGB o l'SDK Aura (si contenderebbero i LED)
            var hid = await AsusHid.DiscoverAsync(openRgb.OfType<OpenRgbDevice>().Select(d => d.Controller.Location));
            if (!aura.Any(d => d.Name.Contains("Falchion", StringComparison.OrdinalIgnoreCase))) list.AddRange(hid);
            _devices = list;
        }
        finally { _refreshLock.Release(); }
        DevicesChanged?.Invoke();
    }

    /// <summary>Ricontrolla periodicamente: riconnessione a OpenRGB, periferiche collegate/scollegate.</summary>
    public void StartWatching(TimeSpan interval)
    {
        _ = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(interval);
            try
            {
                while (await timer.WaitForNextTickAsync(_cts.Token))
                {
                    try { await RefreshAsync(); } catch { }
                }
            }
            catch (OperationCanceledException) { }
        });
    }

    public void Dispose()
    {
        _cts.Cancel();
        OpenRgb.Dispose();
        Aura.Dispose(); // restituisce i LED ad Armoury Crate
        AsusHid.Dispose();
    }
}
