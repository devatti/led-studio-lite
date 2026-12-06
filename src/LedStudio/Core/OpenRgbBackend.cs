using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace LedStudio.Core;

/// <summary>
/// Backend OpenRGB: si collega al server SDK di OpenRGB (avviandolo se serve) ed espone
/// ogni controller come <see cref="ILightDevice"/>.
/// </summary>
public sealed class OpenRgbBackend : IDisposable
{
    private readonly AppSettings _settings;
    private readonly OpenRgbClient _client = new();
    private List<ILightDevice> _devices = new();
    private volatile bool _faulted;
    private bool _launched;
    private int _lastCount = -1; // con lo stesso numero di controller si tengono gli oggetti (modalità custom già impostata)

    public OpenRgbBackend(AppSettings settings) => _settings = settings;

    public string Status { get; private set; } = "Non connesso";
    public bool IsConnected => _client.IsConnected && !_faulted;

    internal void MarkFaulted() => _faulted = true;

    public async Task<IReadOnlyList<ILightDevice>> DiscoverAsync()
    {
        try
        {
            if (!IsConnected)
            {
                _devices = new();
                _lastCount = -1;
                _faulted = false;
                if (!await _client.ConnectAsync(_settings.OpenRgbHost, _settings.OpenRgbPort))
                {
                    if (_settings.LaunchOpenRgb && !_launched && TryLaunchServer())
                    {
                        _launched = true;
                        Status = "Avvio del server OpenRGB…";
                        for (int i = 0; i < 30 && !_client.IsConnected; i++)
                        {
                            await Task.Delay(1000);
                            await _client.ConnectAsync(_settings.OpenRgbHost, _settings.OpenRgbPort);
                        }
                    }
                    if (!_client.IsConnected)
                    {
                        Status = FindOpenRgb() is null ? "OpenRGB non installato" : "Server OpenRGB non attivo";
                        return Array.Empty<ILightDevice>();
                    }
                }
            }

            int count = await _client.GetControllerCountAsync();
            if (count != _lastCount)
            {
                var list = new List<ILightDevice>();
                for (int i = 0; i < count; i++)
                {
                    var c = await ApplySavedZonesAsync(await _client.GetControllerAsync(i));
                    // i controller con uscite configurabili restano in lista anche a 0 LED, per poterli configurare
                    if (c.LedCount > 0 || c.Zones.Exists(z => z.IsResizable)) list.Add(new OpenRgbDevice(this, _client, c));
                }
                _devices = list;
                _lastCount = count;
            }
            Status = $"Connesso · {_devices.Count} dispositivi";
            return _devices;
        }
        catch (Exception ex)
        {
            _client.Disconnect();
            _devices = new();
            Status = "Errore OpenRGB: " + ex.Message;
            return Array.Empty<ILightDevice>();
        }
    }

    /// <summary>Reimposta in OpenRGB il numero di LED salvato per le zone ridimensionabili.</summary>
    private async Task<OpenRgbController> ApplySavedZonesAsync(OpenRgbController c)
    {
        bool changed = false;
        foreach (var z in c.Zones)
        {
            if (!z.IsResizable) continue;
            var cfg = _settings.GetZone(OpenRgbDevice.IdFor(c), z.Index);
            if (cfg is null) continue;
            int size = Math.Clamp(cfg.Leds, z.Min, z.Max);
            if (size == z.Count) continue;
            await _client.ResizeZoneAsync(c.Index, z.Index, size);
            changed = true;
        }
        if (!changed) return c;
        await Task.Delay(150);
        return await _client.GetControllerAsync(c.Index);
    }

    /// <summary>
    /// Salva i LED di una zona. Va seguito da <see cref="DeviceManager.RefreshAsync"/>, che la applica in OpenRGB.
    /// </summary>
    public void SetZoneConfig(string deviceId, int zone, ZoneConfig config)
    {
        _settings.SetZone(deviceId, zone, config);
        _lastCount = -1; // forza la rilettura dei controller al prossimo DiscoverAsync
    }

    /// <summary>
    /// Imposta su ogni dispositivo abilitato la modalità hardware dell'effetto «a riposo».
    /// Con <paramref name="apply"/> falso dice soltanto cosa verrebbe usato.
    /// </summary>
    public async Task<List<IdleSupport>> ApplyIdleAsync(IdleEffect fx, Rgb color, bool apply)
    {
        var result = new List<IdleSupport>();
        foreach (var d in _devices.OfType<OpenRgbDevice>())
        {
            if (d.LedCount <= 0 || _settings.IsDisabled(d.Id)) continue;
            var mode = IdleLighting.Pick(d.Controller, fx, color, out bool perLed);
            result.Add(new IdleSupport(d.Name, mode?.Name, mode?.Persists == true));
            if (mode is null || !apply || !IsConnected) continue;
            try
            {
                await _client.UpdateModeAsync(d.Controller.Index, mode);
                if (perLed) await _client.UpdateLedsAsync(d.Controller.Index, Enumerable.Repeat(color, d.LedCount).ToArray());
                d.ResetCustomMode();
            }
            catch { MarkFaulted(); }
        }
        return result;
    }

    private bool TryLaunchServer()
    {
        try
        {
            if (Process.GetProcessesByName("OpenRGB").Length > 0) return true; // già in esecuzione: aspettiamo il server
            var path = FindOpenRgb();
            if (path is null) return false;
            Process.Start(new ProcessStartInfo(path, "--server --startminimized")
            {
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(path)!,
                WindowStyle = ProcessWindowStyle.Minimized
            });
            return true;
        }
        catch { return false; }
    }

    public string? FindOpenRgb()
    {
        var candidates = new List<string?>
        {
            _settings.OpenRgbPath,
            Path.Combine(AppContext.BaseDirectory, "OpenRGB", "OpenRGB.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "OpenRGB", "OpenRGB.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "OpenRGB", "OpenRGB.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "OpenRGB", "OpenRGB.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenRGB", "OpenRGB.exe"),
        };
        return candidates.FirstOrDefault(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p));
    }

    public void Dispose() => _client.Dispose();
}

internal sealed class OpenRgbDevice : ILightDevice, IZoneConfigurable
{
    private readonly OpenRgbBackend _backend;
    private readonly OpenRgbClient _client;
    private readonly OpenRgbController _c;
    private bool _customModeSet;

    public OpenRgbDevice(OpenRgbBackend backend, OpenRgbClient client, OpenRgbController c)
    {
        _backend = backend;
        _client = client;
        _c = c;
    }

    public static string IdFor(OpenRgbController c) => "openrgb:" + c.Key;

    public OpenRgbController Controller => _c;

    /// <summary>Dopo una modalità hardware il prossimo frame deve rimettere la modalità custom.</summary>
    public void ResetCustomMode() => _customModeSet = false;

    public string Id => IdFor(_c);

    public IReadOnlyList<ZoneInfo> ConfigurableZones =>
        _c.Zones.FindAll(z => z.IsResizable).ConvertAll(z => new ZoneInfo(z.Index, z.Name, z.Min, z.Max, z.Count));
    public string Name => _c.Name;
    public string Kind => _c.TypeName;
    public string Backend => "OpenRGB";
    public int LedCount => _c.LedCount;
    public bool IsAvailable => _backend.IsConnected;

    public async Task SetColorsAsync(Rgb[] colors)
    {
        try
        {
            if (!_customModeSet)
            {
                await _client.SetCustomModeAsync(_c.Index);
                _customModeSet = true;
            }
            await _client.UpdateLedsAsync(_c.Index, colors);
        }
        catch
        {
            _backend.MarkFaulted();
            throw;
        }
    }
}
