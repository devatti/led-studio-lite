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
            bool razer = RazerHid.CanPersist(d.Name);
            result.Add(new IdleSupport(d.Name, mode?.Name, mode?.Persists == true || (razer && mode is not null)));
            if (mode is null || !apply) continue;
            // Razer: prima di tutto, via HID e senza OpenRGB (veloce e indipendente dal server, che allo
            // spegnimento può non rispondere); il comando salva l'effetto e lo rende anche attivo
            bool done = false;
            if (razer)
            {
                try { done = RazerHid.Persist(d.Name, fx, color); } catch { }
                Log.Write($"  {d.Name}: Razer HID {(done ? "ok" : "non riuscito")}");
            }
            if (!done && IsConnected)
            {
                try
                {
                    await _client.UpdateModeAsync(d.Controller.Index, mode);
                    if (perLed) await _client.UpdateLedsAsync(d.Controller.Index, Enumerable.Repeat(color, d.LedCount).ToArray());
                    Log.Write($"  {d.Name}: OpenRGB «{mode.Name}» ok");
                }
                catch (Exception ex) { MarkFaulted(); Log.Write($"  {d.Name}: OpenRGB errore {ex.Message}"); }
            }
            d.ResetCustomMode();
        }
        return result;
    }

    /// <summary>
    /// Scrive l'effetto «a riposo» nella memoria delle periferiche che OpenRGB non sa salvare (Razer), così
    /// resta valido anche se LED Studio Lite viene chiuso in modo brusco o il PC si spegne prima dell'uscita.
    /// Cambia anche l'effetto attivo: il motore riprende il controllo al frame successivo.
    /// </summary>
    public void PersistIdle(IdleEffect fx, Rgb color)
    {
        foreach (var d in _devices.OfType<OpenRgbDevice>())
        {
            if (d.LedCount <= 0 || _settings.IsDisabled(d.Id) || !RazerHid.CanPersist(d.Name)) continue;
            try { RazerHid.Persist(d.Name, fx, color); } catch { }
            d.ResetCustomMode();
        }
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

    private LedLayout? _layout;

    /// <summary>
    /// Disposizione dai dati di OpenRGB: le zone a matrice (tastiere) danno X/Y reali,
    /// gli altri LED restano in fila.
    /// </summary>
    public LedLayout Layout => _layout ??= BuildLayout(_c);

    private static LedLayout BuildLayout(OpenRgbController c)
    {
        int n = c.LedCount;
        var layout = LedLayout.Linear(n);
        var pos = layout.Positions;
        bool is2D = false;
        int start = 0;
        foreach (var z in c.Zones)
        {
            if (z.Matrix is { } map && z.MatrixWidth > 0 && z.MatrixHeight > 0)
            {
                // LED che non compaiono nella mappa (celle senza tasto): posizione dedotta dall'ordine per righe
                for (int k = 0; k < z.Count && start + k < n; k++)
                    pos[start + k] = new LedPos(
                        z.MatrixWidth == 1 ? 0.5f : (float)(k % z.MatrixWidth) / (z.MatrixWidth - 1),
                        z.MatrixHeight == 1 ? 0.5f : Math.Min(1f, (float)(k / z.MatrixWidth) / (z.MatrixHeight - 1)));
                for (int r = 0; r < z.MatrixHeight; r++)
                    for (int col = 0; col < z.MatrixWidth; col++)
                    {
                        uint idx = map[r * z.MatrixWidth + col];
                        if (idx == uint.MaxValue || start + idx >= n) continue;
                        pos[start + idx] = new LedPos(
                            z.MatrixWidth == 1 ? 0.5f : (float)col / (z.MatrixWidth - 1),
                            z.MatrixHeight == 1 ? 0.5f : (float)r / (z.MatrixHeight - 1));
                        is2D = true;
                    }
            }
            start += z.Count;
        }
        return layout with { Is2D = is2D };
    }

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
