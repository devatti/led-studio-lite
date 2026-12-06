using System;
using System.Collections.Generic;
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
    }

    public OpenRgbBackend OpenRgb { get; }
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
            list.AddRange(await OpenRgb.DiscoverAsync());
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
    }
}
