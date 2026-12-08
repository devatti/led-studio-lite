using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace LedStudio.Core;

/// <summary>
/// Driver diretto (HID, senza Armoury Crate né OpenRGB) per le tastiere ASUS ROG Falchion.
/// Scritto dal formato dei comandi documentato pubblicamente per la Falchion originale; la Falchion Ace
/// (0B05:1A64) usa lo stesso protocollo (provato); all'apertura il log riporta la versione del firmware.
/// <para>
/// Report di output da 64 byte (più l'id 0) sull'interfaccia con usage page 0xFF00:
/// <c>51 2C mode 00 speed bright colorMode dir 02 R G B</c> imposta un effetto (mode 0x0F = Direct, necessario per
/// i colori per tasto), <c>C0 81 n 00</c> + n×(id R G B) con n ≤ 15 colora i tasti, <c>50 55</c> salva in memoria,
/// <c>12 00</c> chiede la versione del firmware. Id del LED = colonna × 8 + riga (5 righe, 15 colonne).
/// </para>
/// I colori per tasto non vengono salvati: dopo uno spegnimento la tastiera riprende l'ultimo effetto salvato,
/// quindi qui si salva solo l'effetto «a riposo» e mai mentre è attiva la modalità Direct.
/// </summary>
public sealed class AsusKeyboardHid : IDisposable
{
    private const ushort AsusVid = 0x0B05;

    private static readonly (ushort Pid, string Name)[] Models =
    {
        (0x193C, "ASUS ROG Falchion"),
        (0x193E, "ASUS ROG Falchion (wireless)"),
        (0x1A64, "ASUS ROG Falchion Ace"),
    };

    private readonly Dictionary<string, FalchionDevice> _devices = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<ushort> _loggedMissing = new();

    public string Status { get; private set; } = "—";

    /// <summary>
    /// Cerca le tastiere collegate. <paramref name="takenLocations"/> sono le posizioni dei dispositivi OpenRGB:
    /// una tastiera già gestita da OpenRGB viene lasciata a lui.
    /// </summary>
    public async Task<IReadOnlyList<ILightDevice>> DiscoverAsync(IEnumerable<string> takenLocations)
    {
        var taken = takenLocations.ToList();
        var found = new List<ILightDevice>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (pid, name) in Models)
        {
            string tag = $"vid_{AsusVid:x4}&pid_{pid:x4}";
            List<HidInterface> interfaces;
            try { interfaces = HidNative.Interfaces(AsusVid, pid); }
            catch { continue; }
            if (interfaces.Count == 0) continue;
            if (taken.Any(l => l.Contains(tag, StringComparison.OrdinalIgnoreCase))) continue;

            // interfaccia di controllo: usage page vendor 0xFF00 con report di output da 64 byte (+ id)
            var ctl = interfaces.FirstOrDefault(i => i.UsagePage == 0xFF00 && i.OutputLength >= 65)
                      ?? interfaces.FirstOrDefault(i => i.UsagePage >= 0xFF00 && i.OutputLength >= 65);
            if (ctl is null)
            {
                if (_loggedMissing.Add(pid))
                {
                    Log.Write($"{name}: nessuna interfaccia di controllo. Interfacce trovate:");
                    foreach (var i in interfaces)
                        Log.Write($"  page 0x{i.UsagePage:X4} usage 0x{i.Usage:X2} in {i.InputLength} out {i.OutputLength} feature {i.FeatureLength}");
                }
                continue;
            }
            seen.Add(ctl.Path);
            if (!_devices.TryGetValue(ctl.Path, out var dev) || dev.IsBroken)
            {
                dev?.Dispose();
                Log.Write($"{name} ({AsusVid:X4}:{pid:X4}): interfacce {string.Join(", ", interfaces.Select(i => $"0x{i.UsagePage:X4}/{i.InputLength}/{i.OutputLength}"))}");
                dev = await Task.Run(() => FalchionDevice.Open(name, pid, ctl));
                if (dev is null) continue;
                lock (_devices) _devices[ctl.Path] = dev;
            }
            found.Add(dev);
        }
        lock (_devices)
        {
            foreach (var gone in _devices.Keys.Where(k => !seen.Contains(k)).ToList())
            {
                _devices[gone].Dispose();
                _devices.Remove(gone);
            }
        }
        Status = found.Count == 0 ? "Nessuna tastiera" : $"{found.Count} tastiere";
        return found;
    }

    /// <summary>Mette l'effetto «a riposo» come effetto hardware, eventualmente salvandolo in memoria.</summary>
    public List<IdleSupport> ApplyIdle(IdleEffect fx, Rgb color, bool save)
    {
        var result = new List<IdleSupport>();
        List<FalchionDevice> devices;
        lock (_devices) devices = _devices.Values.ToList();
        foreach (var d in devices)
        {
            bool ok = d.ApplyEffect(fx, color, save);
            Log.Write($"  {d.Name}: effetto {fx} {(ok ? "ok" : "non riuscito")}{(save ? " (salvato)" : "")}");
            result.Add(new IdleSupport(d.Name, ok ? IdleName(fx) : null, ok));
        }
        return result;
    }

    private static string IdleName(IdleEffect fx) => fx switch
    {
        IdleEffect.Static => "Static", IdleEffect.Breathing => "Breathing",
        IdleEffect.Rainbow => "Spectrum Cycle", _ => "Off"
    };

    public void Dispose()
    {
        lock (_devices)
        {
            foreach (var d in _devices.Values) d.Dispose();
            _devices.Clear();
        }
    }

    private sealed class FalchionDevice : ILightDevice, IDisposable
    {
        private const int Rows = 5, Columns = 15;
        private const int KeysPerPacket = 15;
        private const byte ModeDirect = 0x0F;

        private readonly object _gate = new();
        private readonly SafeFileHandle _handle;
        private readonly FileStream _stream;
        private readonly int _reportLength;
        private readonly int _inputLength;
        private readonly int[] _sent = new int[Rows * Columns]; // colore già inviato per LED, -1 = da inviare
        private bool _direct;
        private long _fullResendAt;

        private FalchionDevice(string name, ushort pid, SafeFileHandle handle, FileStream stream, HidInterface hid)
        {
            Name = name;
            Id = $"asushid:{pid:X4}";
            _handle = handle;
            _stream = stream;
            _reportLength = hid.OutputLength;
            _inputLength = hid.InputLength;
            Array.Fill(_sent, -1);
            // LED i = colonna × 5 + riga: l'ordine per colonne coincide con l'id del firmware (colonna × 8 + riga)
            var pos = new LedPos[Rows * Columns];
            for (int c = 0; c < Columns; c++)
                for (int r = 0; r < Rows; r++)
                    pos[c * Rows + r] = new LedPos((float)c / (Columns - 1), (float)r / (Rows - 1));
            Layout = new LedLayout(pos, true);
        }

        public static FalchionDevice? Open(string name, ushort pid, HidInterface hid)
        {
            var handle = HidNative.OpenReadWrite(hid.Path);
            if (handle.IsInvalid)
            {
                Log.Write($"  apertura non riuscita (errore {System.Runtime.InteropServices.Marshal.GetLastWin32Error()}): " +
                          "un altro programma (Armoury Crate?) potrebbe usarla in modo esclusivo");
                handle.Dispose();
                return null;
            }
            FileStream stream;
            try { stream = new FileStream(handle, FileAccess.ReadWrite, 0, true); }
            catch (Exception ex)
            {
                Log.Write("  apertura non riuscita: " + ex.Message);
                handle.Dispose();
                return null;
            }
            var dev = new FalchionDevice(name, pid, handle, stream, hid);
            // versione del firmware: serve a capire dal log se il protocollo corrisponde (risposta «12 00 ...»)
            var reply = dev.Query(new byte[] { 0x12, 0x00 });
            Log.Write(reply is null
                ? "  nessuna risposta a 12 00 (protocollo forse diverso)"
                : $"  risposta: {Convert.ToHexString(reply, 0, Math.Min(16, reply.Length))}" +
                  (reply.Length > 6 && reply[1] == 0x12 && reply[2] == 0x00 ? $" · firmware {reply[5]:X2}.{reply[6]:X2}.{reply[7]:X2}" : ""));
            return dev;
        }

        public string Id { get; }
        public string Name { get; }
        public string Kind => "Tastiera";
        public string Backend => "HID diretto";
        public int LedCount => Rows * Columns;
        public bool IsAvailable => !IsBroken;
        public LedLayout Layout { get; }
        public bool IsBroken { get; private set; }

        public Task SetColorsAsync(Rgb[] colors)
        {
            lock (_gate)
            {
                if (IsBroken) return Task.CompletedTask;
                try { WriteFrame(colors); }
                catch (Exception ex)
                {
                    IsBroken = true; // scollegata: verrà riaperta al prossimo controllo dei dispositivi
                    Log.Write($"{Name}: errore di scrittura {ex.Message}");
                }
            }
            return Task.CompletedTask;
        }

        private void WriteFrame(Rgb[] colors)
        {
            long now = Environment.TickCount64;
            if (!_direct)
            {
                Send(EffectPacket(ModeDirect, 0, 100, Rgb.Black));
                _direct = true;
                Array.Fill(_sent, -1);
            }
            if (now >= _fullResendAt)
            {
                Array.Fill(_sent, -1); // ogni tanto tutto, nel caso la tastiera abbia perso qualcosa
                _fullResendAt = now + 2000;
            }
            var packet = new List<(byte Id, Rgb Color)>(KeysPerPacket);
            int n = Math.Min(colors.Length, LedCount);
            for (int i = 0; i < n; i++)
            {
                var c = colors[i];
                int rgb = c.R << 16 | c.G << 8 | c.B;
                if (_sent[i] == rgb) continue;
                _sent[i] = rgb;
                packet.Add(((byte)(i / Rows * 8 + i % Rows), c));
                if (packet.Count == KeysPerPacket) { SendKeys(packet); packet.Clear(); }
            }
            if (packet.Count > 0) SendKeys(packet);
        }

        private void SendKeys(List<(byte Id, Rgb Color)> keys)
        {
            var d = new byte[4 + keys.Count * 4];
            d[0] = 0xC0; d[1] = 0x81; d[2] = (byte)keys.Count;
            for (int k = 0; k < keys.Count; k++)
            {
                int o = 4 + k * 4;
                d[o] = keys[k].Id; d[o + 1] = keys[k].Color.R; d[o + 2] = keys[k].Color.G; d[o + 3] = keys[k].Color.B;
            }
            Send(d);
        }

        /// <summary>Effetto hardware; con <paramref name="save"/> resta anche dopo lo spegnimento.</summary>
        public bool ApplyEffect(IdleEffect fx, Rgb color, bool save)
        {
            lock (_gate)
            {
                if (IsBroken) return false;
                try
                {
                    var packet = fx switch
                    {
                        IdleEffect.Static => EffectPacket(0, 0, 100, color),
                        IdleEffect.Breathing => EffectPacket(1, 0x60, 100, color),
                        IdleEffect.Rainbow => EffectPacket(2, 0x60, 100, color),
                        _ => EffectPacket(0, 0, 0, Rgb.Black), // luminosità 0 = spento
                    };
                    Send(packet);
                    if (save)
                    {
                        Thread.Sleep(20);
                        Send(new byte[] { 0x50, 0x55 });
                        Thread.Sleep(60);
                    }
                    _direct = false; // il prossimo fotogramma rimette la modalità Direct (senza salvarla)
                    return true;
                }
                catch (Exception ex)
                {
                    IsBroken = true;
                    Log.Write($"{Name}: errore {ex.Message}");
                    return false;
                }
            }
        }

        private static byte[] EffectPacket(byte mode, byte speed, byte brightness, Rgb c) =>
            new byte[] { 0x51, 0x2C, mode, 0x00, speed, brightness, 0x00, 0x00, 0x02, c.R, c.G, c.B };

        /// <summary>Report di output: id 0 + dati, lungo quanto richiesto dall'interfaccia.</summary>
        private void Send(byte[] data)
        {
            var report = new byte[_reportLength];
            Array.Copy(data, 0, report, 1, Math.Min(data.Length, _reportLength - 1));
            _stream.Write(report, 0, report.Length);
        }

        /// <summary>Invia un comando e attende la risposta (al massimo 300 ms). Null se non arriva.</summary>
        private byte[]? Query(byte[] data)
        {
            if (_inputLength <= 0) return null;
            try
            {
                Send(data);
                using var cts = new CancellationTokenSource(300);
                var buf = new byte[_inputLength];
                while (true)
                {
                    int read = _stream.ReadAsync(buf, 0, buf.Length, cts.Token).GetAwaiter().GetResult();
                    if (read <= 0) return null;
                    // si salta qualche eventuale report vecchio: la risposta ripete il comando
                    if (buf[1] == data[0] && buf[2] == data[1]) return buf[..read];
                }
            }
            catch { return null; }
        }

        public void Dispose()
        {
            try { _stream.Dispose(); } catch { }
            _handle.Dispose();
        }
    }
}
