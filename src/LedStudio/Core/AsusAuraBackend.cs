using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace LedStudio.Core;

/// <summary>
/// Backend ASUS Aura: usa l'SDK Aura (COM, ProgID <c>aura.sdk.1</c>) che ASUS installa con Armoury Crate
/// (servizio LightingService). Copre le periferiche Aura Sync che OpenRGB non conosce, come la ROG Falchion Ace.
/// L'SDK non viene distribuito con l'app: se manca il backend resta spento.
/// <para>
/// <c>SwitchMode()</c> toglie il controllo dei LED ad Armoury Crate, <c>ReleaseControl(0)</c> glielo restituisce
/// (all'uscita e allo spegnimento: Armoury Crate rimette il suo effetto). Tutte le chiamate COM passano da un
/// thread STA dedicato; i colori vengono inviati al massimo ogni 50 ms, come suggerisce ASUS.
/// </para>
/// </summary>
public sealed class AsusAuraBackend : IDisposable
{
    public const string ProgId = "aura.sdk.1";
    private const int FlushIntervalMs = 50;

    private readonly AppSettings _settings;
    private readonly BlockingCollection<Action> _queue = new();
    private readonly object _threadGate = new();
    private Thread? _thread;
    private dynamic? _sdk;
    private dynamic? _collection; // tenuta in vita: l'SDK può andare in errore se la collezione viene liberata
    private List<AuraDevice> _devices = new();
    private volatile bool _controlling;
    private volatile bool _faulted;
    private bool _disposed;

    public AsusAuraBackend(AppSettings settings) => _settings = settings;

    public string Status { get; private set; } = "—";
    internal bool IsControlling => _controlling && !_faulted;

    public async Task<IReadOnlyList<ILightDevice>> DiscoverAsync()
    {
        if (_disposed) return Array.Empty<ILightDevice>();
        if (!_settings.UseAsusAura)
        {
            if (_controlling) await RunAsync(ReleaseOnThread);
            Status = "Disattivato nelle impostazioni";
            return Array.Empty<ILightDevice>();
        }
        if (_controlling && !_faulted && _devices.Count > 0) return _devices;

        var type = Type.GetTypeFromProgID(ProgId);
        if (type is null)
        {
            Status = "SDK non installato (arriva con Armoury Crate)";
            return Array.Empty<ILightDevice>();
        }
        try
        {
            var list = await RunAsync(() => OpenOnThread(type));
            _devices = list;
            Status = list.Count == 0 ? "Nessun dispositivo" : $"{list.Count} dispositivi";
            return list;
        }
        catch (Exception ex)
        {
            _devices = new();
            Status = "Errore: " + ex.Message;
            Log.Write("ASUS Aura: errore " + ex.Message);
            try { await RunAsync(ReleaseOnThread); } catch { }
            return Array.Empty<ILightDevice>();
        }
    }

    /// <summary>Restituisce i LED ad Armoury Crate (fine sessione, uscita). Sincrono, al massimo 1,5 s.</summary>
    public void Release()
    {
        if (!_controlling) return;
        try { RunAsync(ReleaseOnThread).Wait(1500); } catch { }
    }

    // ---------- thread STA ----------

    private List<AuraDevice> OpenOnThread(Type type)
    {
        _faulted = false;
        _sdk ??= Activator.CreateInstance(type) ?? throw new InvalidOperationException("SDK Aura non disponibile");
        _sdk.SwitchMode();
        _controlling = true;
        _collection = _sdk.Enumerate(0);
        int count = ToInt(_collection.Count);
        var list = new List<AuraDevice>();
        var names = new Dictionary<string, int>();
        Log.Write($"ASUS Aura: {count} dispositivi");
        for (int i = 0; i < count; i++)
        {
            dynamic dev = Item(_collection, i);
            string name = ((string?)dev.Name ?? "").Trim();
            if (name.Length == 0) name = "Dispositivo ASUS Aura";
            uint devType = (uint)Convert.ToInt64((object)dev.Type);
            dynamic lights = dev.Lights;
            int n = ToInt(lights.Count);
            var lamps = new object[n];
            for (int j = 0; j < n; j++) lamps[j] = Item(lights, j);
            Log.Write($"  {name} · tipo 0x{devType:X} · {n} LED");
            if (n == 0) continue;
            names[name] = names.TryGetValue(name, out int k) ? k + 1 : 0;
            string id = names[name] == 0 ? name : $"{name}#{names[name]}";
            list.Add(new AuraDevice(this, "aura:" + id, name, KindOf(devType), dev, lamps));
        }
        if (list.Count == 0) ReleaseOnThread(); // niente da comandare: Armoury Crate resta libero
        return list;
    }

    private void ReleaseOnThread()
    {
        try { _sdk?.ReleaseControl(0); } catch { }
        _controlling = false;
        _devices = new();
    }

    private void FlushOnThread()
    {
        if (!_controlling || _faulted) return;
        foreach (var d in _devices)
        {
            try { d.Flush(); }
            catch (Exception ex)
            {
                _faulted = true; // al prossimo controllo dei dispositivi si riapre l'SDK
                Status = "Errore: " + ex.Message;
                Log.Write($"ASUS Aura: {d.Name} errore {ex.Message}");
                return;
            }
        }
    }

    private Task<T> RunAsync<T>(Func<T> f)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        EnsureThread();
        _queue.Add(() =>
        {
            try { tcs.SetResult(f()); }
            catch (Exception ex) { tcs.SetException(ex); }
        });
        return tcs.Task;
    }

    private Task RunAsync(Action a) => RunAsync(() => { a(); return true; });

    private void EnsureThread()
    {
        lock (_threadGate)
        {
            if (_thread is not null) return;
            _thread = new Thread(Loop) { IsBackground = true, Name = "ASUS Aura" };
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start();
        }
    }

    private void Loop()
    {
        long next = Environment.TickCount64;
        try
        {
            while (!_queue.IsCompleted)
            {
                int wait = (int)Math.Clamp(next - Environment.TickCount64, 0, FlushIntervalMs);
                if (_queue.TryTake(out var action, wait)) { action(); continue; }
                FlushOnThread();
                next = Environment.TickCount64 + FlushIntervalMs;
            }
        }
        catch (InvalidOperationException) { } // coda chiusa
    }

    // ---------- utilità COM ----------

    private static int ToInt(object value) => Convert.ToInt32(value);

    /// <summary>Elemento di una collezione Aura: proprietà predefinita (<c>c[i]</c>), altrimenti <c>Item(i)</c>.</summary>
    private static dynamic Item(dynamic collection, int index)
    {
        try { return collection[index]; }
        catch { return collection.Item(index); }
    }

    private static string KindOf(uint type) => (type & 0xFFFF0000) switch
    {
        0x10000 => "Scheda madre",
        0x20000 => "Scheda video",
        0x30000 => "Monitor",
        0x40000 => "Cuffie",
        0x50000 => "Microfono",
        0x70000 => "RAM",
        0x80000 => "Tastiera",
        0x90000 => "Mouse",
        0xB0000 => "Case",
        0xD0000 => "Dissipatore",
        _ => "Dispositivo"
    };

    public void Dispose()
    {
        if (_disposed) return;
        Release();
        _disposed = true;
        _queue.CompleteAdding();
    }

    /// <summary>Dispositivo dell'SDK Aura. I colori arrivano dal motore e vengono scritti dal thread STA.</summary>
    private sealed class AuraDevice : ILightDevice
    {
        private readonly AsusAuraBackend _backend;
        private readonly dynamic _device;
        private readonly object[] _lights;
        private readonly int[] _applied; // colore già scritto per LED (0x00BBGGRR), -1 = mai
        private Rgb[]? _pending;
        private bool _useComponents; // se la proprietà Color non è accettata si usano Red/Green/Blue

        public AuraDevice(AsusAuraBackend backend, string id, string name, string kind, dynamic device, object[] lights)
        {
            _backend = backend;
            Id = id;
            Name = name;
            Kind = kind;
            _device = device;
            _lights = lights;
            _applied = new int[lights.Length];
            Array.Fill(_applied, -1);
        }

        public string Id { get; }
        public string Name { get; }
        public string Kind { get; }
        public string Backend => "ASUS Aura";
        public int LedCount => _lights.Length;
        public bool IsAvailable => _backend.IsControlling;

        public Task SetColorsAsync(Rgb[] colors)
        {
            Interlocked.Exchange(ref _pending, colors);
            return Task.CompletedTask;
        }

        /// <summary>Solo dal thread STA: scrive i LED cambiati e chiama Apply.</summary>
        public void Flush()
        {
            var colors = Interlocked.Exchange(ref _pending, null);
            if (colors is null) return;
            bool changed = false;
            int n = Math.Min(colors.Length, _lights.Length);
            for (int i = 0; i < n; i++)
            {
                var c = colors[i];
                int bgr = c.B << 16 | c.G << 8 | c.R;
                if (_applied[i] == bgr) continue;
                dynamic light = _lights[i];
                if (!_useComponents)
                {
                    try { light.Color = (uint)bgr; }
                    catch { _useComponents = true; }
                }
                if (_useComponents)
                {
                    light.Red = c.R;
                    light.Green = c.G;
                    light.Blue = c.B;
                }
                _applied[i] = bgr;
                changed = true;
            }
            if (changed) _device.Apply();
        }
    }
}
