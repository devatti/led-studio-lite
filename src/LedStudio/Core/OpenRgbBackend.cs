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
                    var c = await _client.GetControllerAsync(i);
                    if (c.LedCount > 0) list.Add(new OpenRgbDevice(this, _client, c));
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

internal sealed class OpenRgbDevice : ILightDevice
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

    public string Id => $"openrgb:{_c.Name}|{_c.Location}|{_c.Serial}";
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
