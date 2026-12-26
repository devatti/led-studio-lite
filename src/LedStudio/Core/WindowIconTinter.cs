using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace LedStudio.Core;

/// <summary>
/// Ricolora le icone dei programmi aperti (barra delle applicazioni, Alt+Tab), anche se non sono fissati: l'icona
/// appartiene alla finestra, quindi si sostituisce con WM_SETICON e si controlla ogni secondo se ne compaiono di nuove.
/// Vale finché LED Studio è attivo; <see cref="Stop"/> rimette le originali. Restano fuori le app dello Store (icona
/// del pacchetto) e i programmi avviati come amministratore, a cui Windows non lascia mandare messaggi.
/// </summary>
public sealed class WindowIconTinter : IDisposable
{
    private const int Small = 0, Big = 1;

    private sealed class Entry
    {
        public uint Process;
        public nint OriginalBig, OriginalSmall, OurBig, OurSmall;
        public int Changes;
        public bool Ignore;
    }

    private readonly object _gate = new();
    private readonly Dictionary<nint, Entry> _windows = new();
    private Thread? _thread;
    private ManualResetEventSlim? _stop;
    private Rgb _color;
    private IconTintStyle _style;
    private double _amount;

    public void Start(Rgb color, IconTintStyle style, double amount)
    {
        Stop();
        (_color, _style, _amount) = (color, style, amount);
        var stop = _stop = new ManualResetEventSlim();
        _thread = new Thread(() =>
        {
            do
            {
                try { lock (_gate) if (!stop.IsSet) Scan(); }
                catch (Exception ex) { Log.Write("Icone dei programmi aperti: " + ex.Message); }
            } while (!stop.Wait(1000));
        }) { IsBackground = true, Name = "Icone finestre", Priority = ThreadPriority.BelowNormal };
        _thread.Start();
    }

    /// <summary>Si ferma e rimette le icone originali.</summary>
    public void Stop()
    {
        _stop?.Set();
        lock (_gate)
        {
            foreach (var (window, e) in _windows)
            {
                if (!e.Ignore && ProcessOf(window) == e.Process) Restore(window, e);
                Free(e);
            }
            _windows.Clear();
        }
        _thread = null;
    }

    public void Dispose() => Stop();

    private void Scan()
    {
        var open = new HashSet<nint>();
        EnumWindows((w, _) => { if (OnTaskbar(w)) open.Add(w); return true; }, 0);

        foreach (var gone in _windows.Where(p => !open.Contains(p.Key) && ProcessOf(p.Key) != p.Value.Process).Select(p => p.Key).ToList())
        {
            Free(_windows[gone]);
            _windows.Remove(gone);
        }
        foreach (var w in open)
        {
            uint process = ProcessOf(w);
            if (_windows.TryGetValue(w, out var e) && e.Process != process) { Free(e); _windows.Remove(w); e = null; } // numero riusato da Windows
            e ??= _windows[w] = new Entry { Process = process };
            if (!e.Ignore) Update(w, e);
        }
    }

    private void Update(nint window, Entry e)
    {
        if (!Send(window, 0x7F, Big, 0, out nint current)) { e.Ignore = e.OurBig == 0 && ++e.Changes > 3; return; } // WM_GETICON
        if (e.OurBig != 0 && current == e.OurBig) return;
        if (++e.Changes > 30) { e.Ignore = true; return; } // icona animata dal programma: non ci si mette a rincorrerla
        Send(window, 0x7F, Small, 0, out nint small);

        nint source = current != 0 ? current : small != 0 && small != e.OurSmall ? small : GetClassLongPtr(window, -14); // GCLP_HICON
        var image = (source != 0 ? IconImage.FromHandle(source) : null) ?? (ExePath(e.Process) is { } exe ? IconImage.FromProgram(exe) : null);
        if (image is null) { e.Ignore = true; return; }

        var tinted = image.Tint(_color, _style, _amount);
        nint big = tinted.ToHandle(64), little = tinted.ToHandle(24);
        if (big == 0 || little == 0) { DestroyIcon(big); DestroyIcon(little); e.Ignore = true; return; }
        var (oldBig, oldSmall) = (e.OurBig, e.OurSmall);
        if (!Send(window, 0x80, Big, big, out _) || !Send(window, 0x80, Small, little, out _)) // WM_SETICON
        {
            // programma bloccato o protetto: si riprova qualche volta. Le maniglie restano, potrebbe averle ricevute
            e.OurBig = big; e.OurSmall = little; e.OriginalBig = current; e.OriginalSmall = small;
            return;
        }
        e.OriginalBig = current;
        if (small != oldSmall || oldSmall == 0) e.OriginalSmall = small;
        (e.OurBig, e.OurSmall) = (big, little);
        DestroyIcon(oldBig);
        DestroyIcon(oldSmall);
    }

    private static void Restore(nint window, Entry e)
    {
        if (e.OurBig == 0) return;
        // con zero la barra non si aggiorna: chi non aveva un'icona propria riceve quella della sua classe
        nint fallback = GetClassLongPtr(window, -14);
        if (Send(window, 0x7F, Big, 0, out nint big) && big == e.OurBig) Send(window, 0x80, Big, e.OriginalBig != 0 ? e.OriginalBig : fallback, out _);
        if (Send(window, 0x7F, Small, 0, out nint small) && small == e.OurSmall)
            Send(window, 0x80, Small, e.OriginalSmall != 0 ? e.OriginalSmall : e.OriginalBig != 0 ? e.OriginalBig : fallback, out _);
    }

    private static void Free(Entry e)
    {
        DestroyIcon(e.OurBig);
        DestroyIcon(e.OurSmall);
        e.OurBig = e.OurSmall = 0;
    }

    /// <summary>Le finestre che hanno un pulsante sulla barra delle applicazioni.</summary>
    private static bool OnTaskbar(nint w)
    {
        if (!IsWindowVisible(w)) return false;
        long style = GetWindowLongPtr(w, -20); // GWL_EXSTYLE
        bool app = (style & 0x40000) != 0, tool = (style & 0x80) != 0;
        if (!app && (tool || GetWindow(w, 4) != 0)) return false; // GW_OWNER
        var name = new StringBuilder(64);
        GetClassName(w, name, name.Capacity);
        return name.ToString() is not ("ApplicationFrameWindow" or "Windows.UI.Core.CoreWindow" or "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd");
    }

    private static uint ProcessOf(nint w)
    {
        GetWindowThreadProcessId(w, out uint id);
        return id;
    }

    private static string? ExePath(uint process)
    {
        nint h = OpenProcess(0x1000, false, process); // QUERY_LIMITED_INFORMATION
        if (h == 0) return null;
        try
        {
            var text = new StringBuilder(1024);
            int size = text.Capacity;
            return QueryFullProcessImageName(h, 0, text, ref size) ? text.ToString() : null;
        }
        finally { CloseHandle(h); }
    }

    private static bool Send(nint w, uint message, nint wParam, nint lParam, out nint result) =>
        SendMessageTimeout(w, message, wParam, lParam, 0x0002, 200, out result) != 0; // ABORTIFHUNG

    private delegate bool EnumProc(nint window, nint param);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, nint param);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint w);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetWindowLongPtr(nint w, int index);
    [DllImport("user32.dll", EntryPoint = "GetClassLongPtrW")] private static extern nint GetClassLongPtr(nint w, int index);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint w, uint command);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint w, StringBuilder text, int max);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint w, out uint process);
    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
    private static extern nint SendMessageTimeout(nint w, uint message, nint wParam, nint lParam, uint flags, uint timeout, out nint result);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(nint icon);
    [DllImport("kernel32.dll")] private static extern nint OpenProcess(uint access, bool inherit, uint id);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "QueryFullProcessImageNameW")]
    private static extern bool QueryFullProcessImageName(nint process, uint flags, StringBuilder text, ref int size);
}
