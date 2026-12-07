using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Windows.Devices.Enumeration;
using Windows.Devices.Lights;

namespace LedStudio.Core;

/// <summary>
/// Backend nativo Windows 11 "Illuminazione dinamica" (HID LampArray): tastiere, mouse e
/// periferiche compatibili, senza software di terze parti. Quando LED Studio Lite è in background
/// Windows concede il controllo solo se l'app è scelta come controller in
/// Impostazioni › Personalizzazione › Illuminazione dinamica.
/// </summary>
public sealed class DynamicLightingBackend
{
    private readonly Dictionary<string, LampArrayDevice> _cache = new();

    public string Status { get; private set; } = "—";

    public static bool IsSupported => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000);

    public async Task<IReadOnlyList<ILightDevice>> DiscoverAsync()
    {
        if (!IsSupported)
        {
            Status = "Richiede Windows 11";
            return Array.Empty<ILightDevice>();
        }
        try
        {
            var result = new List<ILightDevice>();
            var infos = await DeviceInformation.FindAllAsync(LampArray.GetDeviceSelector());
            foreach (var info in infos)
            {
                if (!_cache.TryGetValue(info.Id, out var dev))
                {
                    var lamp = await LampArray.FromIdAsync(info.Id);
                    if (lamp is null) continue;
                    dev = new LampArrayDevice(info.Id, info.Name, lamp);
                    _cache[info.Id] = dev;
                }
                result.Add(dev);
            }
            Status = result.Count == 0 ? "Nessun dispositivo" : $"{result.Count} dispositivi";
            return result;
        }
        catch (Exception ex)
        {
            Status = "Errore: " + ex.Message;
            return Array.Empty<ILightDevice>();
        }
    }
}

internal sealed class LampArrayDevice : ILightDevice
{
    private readonly LampArray _lamp;
    private readonly int[] _indices;
    private readonly Windows.UI.Color[] _buffer;

    public LampArrayDevice(string id, string name, LampArray lamp)
    {
        _lamp = lamp;
        Id = "dl:" + id;
        Name = string.IsNullOrWhiteSpace(name) ? "Dispositivo Illuminazione dinamica" : name;
        LedCount = lamp.LampCount;
        _indices = new int[LedCount];
        for (int i = 0; i < LedCount; i++) _indices[i] = i;
        _buffer = new Windows.UI.Color[LedCount];
        Kind = lamp.LampArrayKind switch
        {
            LampArrayKind.Keyboard => "Tastiera",
            LampArrayKind.Mouse => "Mouse",
            LampArrayKind.GameController => "Gamepad",
            LampArrayKind.Peripheral => "Periferica",
            LampArrayKind.Scene => "Luce ambiente",
            LampArrayKind.Notification => "Notifica",
            LampArrayKind.Chassis => "Case",
            LampArrayKind.Wearable => "Indossabile",
            LampArrayKind.Furniture => "Arredo",
            LampArrayKind.Art => "Decorazione",
            _ => "Dispositivo"
        };
        try { _lamp.BrightnessLevel = 1.0; } catch { }
    }

    public string Id { get; }
    public string Name { get; }
    public string Kind { get; }
    public string Backend => "Illuminazione dinamica";
    public int LedCount { get; }

    public bool IsAvailable
    {
        get
        {
            try { return _lamp.IsEnabled; }
            catch { return true; }
        }
    }

    public Task SetColorsAsync(Rgb[] colors)
    {
        int n = Math.Min(colors.Length, LedCount);
        for (int i = 0; i < n; i++)
            _buffer[i] = new Windows.UI.Color { A = 255, R = colors[i].R, G = colors[i].G, B = colors[i].B };
        _lamp.SetColorsForIndices(_buffer, _indices);
        return Task.CompletedTask;
    }
}
