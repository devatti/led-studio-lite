using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace LedStudio.Core;

/// <summary>
/// Client minimale per il protocollo SDK di OpenRGB (porta 6742).
/// OpenRGB fornisce driver per centinaia di dispositivi (schede madri ASUS/MSI/Gigabyte/ASRock,
/// RAM RGB, GPU, ventole, tastiere e mouse Corsair/Razer/Logitech...). Usa la versione di protocollo 0
/// per la massima compatibilità.
/// </summary>
public sealed class OpenRgbClient : IDisposable
{
    private const uint ReqControllerCount = 0;
    private const uint ReqControllerData = 1;
    private const uint SetClientName = 50;
    private const uint DeviceListUpdated = 100;
    private const uint ResizeZone = 1000;
    private const uint UpdateLeds = 1050;
    private const uint SetCustomMode = 1100;

    private TcpClient? _tcp;
    private NetworkStream? _stream;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public bool IsConnected => _tcp?.Connected == true;

    public async Task<bool> ConnectAsync(string host, int port, int timeoutMs = 700)
    {
        Disconnect();
        try
        {
            var tcp = new TcpClient { NoDelay = true };
            using var cts = new CancellationTokenSource(timeoutMs);
            await tcp.ConnectAsync(host, port, cts.Token);
            _tcp = tcp;
            _stream = tcp.GetStream();
            await SendAsync(0, SetClientName, Encoding.ASCII.GetBytes("LED Studio\0"));
            return true;
        }
        catch
        {
            Disconnect();
            return false;
        }
    }

    public void Disconnect()
    {
        try { _stream?.Dispose(); } catch { }
        try { _tcp?.Dispose(); } catch { }
        _stream = null;
        _tcp = null;
    }

    public async Task<int> GetControllerCountAsync()
    {
        await _lock.WaitAsync();
        try
        {
            await SendAsync(0, ReqControllerCount, Array.Empty<byte>());
            var data = await ReadReplyAsync(ReqControllerCount);
            return (int)BitConverter.ToUInt32(data, 0);
        }
        finally { _lock.Release(); }
    }

    public async Task<OpenRgbController> GetControllerAsync(int index)
    {
        await _lock.WaitAsync();
        try
        {
            await SendAsync((uint)index, ReqControllerData, BitConverter.GetBytes(0u));
            var data = await ReadReplyAsync(ReqControllerData);
            return ParseController(index, data);
        }
        finally { _lock.Release(); }
    }

    public async Task SetCustomModeAsync(int index)
    {
        await _lock.WaitAsync();
        try { await SendAsync((uint)index, SetCustomMode, Array.Empty<byte>()); }
        finally { _lock.Release(); }
    }

    /// <summary>Cambia il numero di LED di una zona ridimensionabile (es. uscite ARGB, canali per ventole).</summary>
    public async Task ResizeZoneAsync(int index, int zone, int size)
    {
        var payload = new byte[8];
        BitConverter.TryWriteBytes(payload.AsSpan(0, 4), zone);
        BitConverter.TryWriteBytes(payload.AsSpan(4, 4), size);
        await _lock.WaitAsync();
        try { await SendAsync((uint)index, ResizeZone, payload); }
        finally { _lock.Release(); }
    }

    public async Task UpdateLedsAsync(int index, Rgb[] colors)
    {
        int count = Math.Min(colors.Length, ushort.MaxValue);
        var payload = new byte[4 + 2 + 4 * count];
        BitConverter.TryWriteBytes(payload.AsSpan(0, 4), (uint)payload.Length);
        BitConverter.TryWriteBytes(payload.AsSpan(4, 2), (ushort)count);
        for (int i = 0; i < count; i++)
        {
            int o = 6 + i * 4;
            payload[o] = colors[i].R;
            payload[o + 1] = colors[i].G;
            payload[o + 2] = colors[i].B;
        }
        await _lock.WaitAsync();
        try { await SendAsync((uint)index, UpdateLeds, payload); }
        finally { _lock.Release(); }
    }

    private async Task SendAsync(uint device, uint packetId, byte[] payload)
    {
        if (_stream is null) throw new IOException("Non connesso a OpenRGB");
        var header = new byte[16];
        header[0] = (byte)'O'; header[1] = (byte)'R'; header[2] = (byte)'G'; header[3] = (byte)'B';
        BitConverter.TryWriteBytes(header.AsSpan(4), device);
        BitConverter.TryWriteBytes(header.AsSpan(8), packetId);
        BitConverter.TryWriteBytes(header.AsSpan(12), (uint)payload.Length);
        await _stream.WriteAsync(header);
        if (payload.Length > 0) await _stream.WriteAsync(payload);
    }

    private async Task<byte[]> ReadReplyAsync(uint expectedId)
    {
        if (_stream is null) throw new IOException("Non connesso a OpenRGB");
        using var cts = new CancellationTokenSource(3000);
        while (true)
        {
            var header = new byte[16];
            await _stream.ReadExactlyAsync(header, cts.Token);
            if (header[0] != 'O' || header[1] != 'R' || header[2] != 'G' || header[3] != 'B')
                throw new IOException("Risposta OpenRGB non valida");
            uint id = BitConverter.ToUInt32(header, 8);
            uint size = BitConverter.ToUInt32(header, 12);
            var data = new byte[size];
            if (size > 0) await _stream.ReadExactlyAsync(data, cts.Token);
            if (id == expectedId) return data;
            // ignora notifiche asincrone (es. DeviceListUpdated)
            if (id != DeviceListUpdated) continue;
        }
    }

    private static OpenRgbController ParseController(int index, byte[] d)
    {
        int p = 4; // data_size
        int I32() { int v = BitConverter.ToInt32(d, p); p += 4; return v; }
        uint U32() { uint v = BitConverter.ToUInt32(d, p); p += 4; return v; }
        ushort U16() { ushort v = BitConverter.ToUInt16(d, p); p += 2; return v; }
        string Str()
        {
            int len = U16();
            string s = len > 0 ? Encoding.UTF8.GetString(d, p, len).TrimEnd('\0') : "";
            p += len;
            return s;
        }

        int type = I32();
        string name = Str();
        string description = Str();
        Str(); // version
        string serial = Str();
        string location = Str();

        int numModes = U16();
        I32(); // active mode
        for (int i = 0; i < numModes; i++)
        {
            Str(); I32(); U32(); U32(); U32(); U32(); U32(); U32(); U32(); U32();
            int nc = U16();
            p += 4 * nc;
        }

        var zones = new List<OpenRgbZone>();
        int numZones = U16();
        for (int i = 0; i < numZones; i++)
        {
            string zn = Str(); I32();
            uint min = U32(), max = U32();
            uint count = U32();
            int matrixLen = U16();
            p += matrixLen;
            zones.Add(new OpenRgbZone(i, zn, (int)min, (int)max, (int)count));
        }

        int numLeds = U16();
        return new OpenRgbController(index, name, description, serial, location, type, numLeds, zones);
    }

    public void Dispose() => Disconnect();
}

public sealed record OpenRgbController(
    int Index, string Name, string Description, string Serial, string Location,
    int Type, int LedCount, List<OpenRgbZone> Zones)
{
    /// <summary>Identità stabile: il seriale se c'è (il percorso USB cambia cambiando porta), altrimenti la posizione.</summary>
    public string Key => string.IsNullOrWhiteSpace(Serial) ? $"{Name}|{Location}" : $"{Name}|{Serial}";

    public string TypeName => Type switch
    {
        0 => "Scheda madre", 1 => "RAM", 2 => "Scheda video", 3 => "Dissipatore",
        4 => "Striscia LED", 5 => "Tastiera", 6 => "Mouse", 7 => "Tappetino",
        8 => "Cuffie", 9 => "Supporto cuffie", 10 => "Gamepad", 11 => "Luce",
        12 => "Altoparlante", 13 => "Virtuale", 14 => "Archiviazione", 15 => "Case",
        16 => "Microfono", 17 => "Accessorio", 18 => "Keypad", _ => "Dispositivo"
    };
}

/// <summary>Zona di un controller OpenRGB. Se Min != Max la dimensione è configurabile.</summary>
public sealed record OpenRgbZone(int Index, string Name, int Min, int Max, int Count)
{
    public bool IsResizable => Max > Min;
}
