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
    private const uint UpdateMode = 1101;
    private const uint SaveMode = 1102;
    private const uint ReqProtocolVersion = 40;
    /// <summary>Versione massima usata: la 3 aggiunge la luminosità delle modalità (richiesta per cambiarle) e SaveMode.</summary>
    private const uint MaxProtocol = 3;

    /// <summary>Versione di protocollo concordata con il server (0 con server vecchi).</summary>
    public uint Protocol { get; private set; }

    private TcpClient? _tcp;
    private NetworkStream? _stream;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public bool IsConnected => _tcp?.Connected == true;

    public async Task<bool> ConnectAsync(string host, int port, int timeoutMs = 700)
    {
        // prima si prova a concordare il protocollo 3; i server vecchi non rispondono: si riconnette col protocollo 0
        if (await TryConnectAsync(host, port, timeoutMs, negotiate: true)) return true;
        return await TryConnectAsync(host, port, timeoutMs, negotiate: false);
    }

    private async Task<bool> TryConnectAsync(string host, int port, int timeoutMs, bool negotiate)
    {
        Disconnect();
        try
        {
            var tcp = new TcpClient { NoDelay = true };
            using var cts = new CancellationTokenSource(timeoutMs);
            await tcp.ConnectAsync(host, port, cts.Token);
            _tcp = tcp;
            _stream = tcp.GetStream();
            Protocol = 0;
            if (negotiate)
            {
                await SendAsync(0, ReqProtocolVersion, BitConverter.GetBytes(MaxProtocol));
                var reply = await ReadReplyAsync(ReqProtocolVersion, 1000);
                Protocol = Math.Min(MaxProtocol, BitConverter.ToUInt32(reply, 0));
            }
            await SendAsync(0, SetClientName, Encoding.ASCII.GetBytes("LED Studio Lite\0"));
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
            await SendAsync((uint)index, ReqControllerData, BitConverter.GetBytes(Protocol));
            var data = await ReadReplyAsync(ReqControllerData);
            return ParseController(index, data, Protocol);
        }
        finally { _lock.Release(); }
    }

    public async Task SetCustomModeAsync(int index)
    {
        await _lock.WaitAsync();
        try { await SendAsync((uint)index, SetCustomMode, Array.Empty<byte>()); }
        finally { _lock.Release(); }
    }

    /// <summary>
    /// Attiva una modalità hardware del dispositivo (Statico, Respiro, Arcobaleno…), che il controller
    /// esegue da solo anche senza software. Con il flag AUTOMATIC_SAVE resta salvata anche da spento.
    /// </summary>
    public async Task UpdateModeAsync(int index, OpenRgbMode mode)
    {
        var name = Encoding.UTF8.GetBytes(mode.Name + "\0");
        int nc = mode.Colors.Length;
        bool v3 = Protocol >= 3;
        int size = 4 + 4 + 2 + name.Length + 4 * (v3 ? 12 : 9) + 2 + 4 * nc;
        var payload = new byte[size];
        int p = 0;
        void I32(int v) { BitConverter.TryWriteBytes(payload.AsSpan(p, 4), v); p += 4; }
        void U32(uint v) { BitConverter.TryWriteBytes(payload.AsSpan(p, 4), v); p += 4; }
        void U16(ushort v) { BitConverter.TryWriteBytes(payload.AsSpan(p, 2), v); p += 2; }
        U32((uint)size);
        I32(mode.Index);
        U16((ushort)name.Length); name.CopyTo(payload, p); p += name.Length;
        I32(mode.Value); U32(mode.Flags);
        U32(mode.SpeedMin); U32(mode.SpeedMax);
        if (v3) { U32(mode.BrightnessMin); U32(mode.BrightnessMax); }
        U32(mode.ColorsMin); U32(mode.ColorsMax);
        U32(mode.Speed);
        if (v3) U32(mode.Brightness);
        U32(mode.Direction); U32(mode.ColorMode);
        U16((ushort)nc);
        foreach (var c in mode.Colors) { payload[p] = c.R; payload[p + 1] = c.G; payload[p + 2] = c.B; p += 4; }
        await _lock.WaitAsync();
        try
        {
            await SendAsync((uint)index, UpdateMode, payload);
            // con salvataggio manuale va chiesto esplicitamente (SaveMode esiste dal protocollo 3)
            if (v3 && (mode.Flags & OpenRgbMode.FlagManualSave) != 0) await SendAsync((uint)index, SaveMode, payload);
        }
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

    private async Task<byte[]> ReadReplyAsync(uint expectedId, int timeoutMs = 3000)
    {
        if (_stream is null) throw new IOException("Non connesso a OpenRGB");
        using var cts = new CancellationTokenSource(timeoutMs);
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

    /// <summary>Dati del controller: dal protocollo 1 c'è il produttore, dal 3 la luminosità delle modalità.</summary>
    private static OpenRgbController ParseController(int index, byte[] d, uint protocol)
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
        if (protocol >= 1) Str(); // vendor
        string description = Str();
        Str(); // version
        string serial = Str();
        string location = Str();

        int numModes = U16();
        I32(); // active mode
        var modes = new List<OpenRgbMode>();
        for (int i = 0; i < numModes; i++)
        {
            string mn = Str();
            int value = I32();
            uint flags = U32(), speedMin = U32(), speedMax = U32();
            uint brightMin = 0, brightMax = 0, bright = 0;
            if (protocol >= 3) { brightMin = U32(); brightMax = U32(); }
            uint colorsMin = U32(), colorsMax = U32(), speed = U32();
            if (protocol >= 3) bright = U32();
            uint direction = U32(), colorMode = U32();
            int nc = U16();
            var colors = new Rgb[nc];
            for (int c = 0; c < nc; c++) { colors[c] = new Rgb(d[p], d[p + 1], d[p + 2]); p += 4; }
            modes.Add(new OpenRgbMode(i, mn, value, flags, speedMin, speedMax, colorsMin, colorsMax, speed, direction, colorMode, colors)
            { BrightnessMin = brightMin, BrightnessMax = brightMax, Brightness = bright });
        }

        var zones = new List<OpenRgbZone>();
        int numZones = U16();
        for (int i = 0; i < numZones; i++)
        {
            string zn = Str(); I32();
            uint min = U32(), max = U32();
            uint count = U32();
            int matrixLen = U16();
            int end = p + matrixLen;
            int mh = 0, mw = 0;
            uint[]? map = null;
            if (matrixLen >= 8)
            {
                // mappa a matrice (tastiere): altezza, larghezza, poi l'indice del LED per ogni cella
                mh = (int)U32(); mw = (int)U32();
                if (mh > 0 && mw > 0 && (long)mh * mw * 4 <= matrixLen - 8)
                {
                    map = new uint[mh * mw];
                    for (int k = 0; k < map.Length; k++) map[k] = U32();
                }
            }
            p = end;
            zones.Add(new OpenRgbZone(i, zn, (int)min, (int)max, (int)count) { Matrix = map, MatrixWidth = mw, MatrixHeight = mh });
        }

        int numLeds = U16();
        return new OpenRgbController(index, name, description, serial, location, type, numLeds, zones, modes);
    }

    public void Dispose() => Disconnect();
}

public sealed record OpenRgbController(
    int Index, string Name, string Description, string Serial, string Location,
    int Type, int LedCount, List<OpenRgbZone> Zones, List<OpenRgbMode> Modes)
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

    /// <summary>Indici dei LED (relativi alla zona) per riga; 0xFFFFFFFF = cella vuota. Null se la zona non è a matrice.</summary>
    public uint[]? Matrix { get; init; }
    public int MatrixWidth { get; init; }
    public int MatrixHeight { get; init; }
}

/// <summary>Modalità hardware di un controller OpenRGB (luminosità solo dal protocollo 3).</summary>
public sealed record OpenRgbMode(
    int Index, string Name, int Value, uint Flags, uint SpeedMin, uint SpeedMax, uint ColorsMin, uint ColorsMax,
    uint Speed, uint Direction, uint ColorMode, Rgb[] Colors)
{
    public uint BrightnessMin { get; init; }
    public uint BrightnessMax { get; init; }
    public uint Brightness { get; init; }

    public const uint FlagHasSpeed = 1, FlagHasBrightness = 16, FlagManualSave = 256, FlagAutomaticSave = 512;
    public const uint ColorModeNone = 0, ColorModePerLed = 1, ColorModeSpecific = 2;

    /// <summary>Il dispositivo conserva la modalità anche togliendo corrente.</summary>
    public bool Persists => (Flags & (FlagAutomaticSave | FlagManualSave)) != 0;
}
