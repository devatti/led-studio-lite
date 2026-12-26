using System;
using System.Runtime.InteropServices;

namespace LedStudio.Core;

/// <summary>
/// WPF gira con la scala dello schermo principale: sugli altri schermi Windows riporterebbe misure ridotte.
/// Qui si passa per un momento ai pixel reali.
/// </summary>
public static class MonitorDpi
{
    public static T RealPixels<T>(Func<T> action)
    {
        var old = SetThreadDpiAwarenessContext(-4); // PER_MONITOR_AWARE_V2
        if (old == 0) old = SetThreadDpiAwarenessContext(-3); // Windows 10 meno recenti
        try { return action(); }
        finally { if (old != 0) SetThreadDpiAwarenessContext(old); }
    }

    /// <summary>Copre uno schermo intero con la finestra.</summary>
    public static void Place(nint window, WallpaperMonitor m) =>
        RealPixels(() => SetWindowPos(window, 0, m.Left, m.Top, m.Width, m.Height, 0x0004 | 0x0010)); // NOZORDER | NOACTIVATE

    [DllImport("user32.dll")] private static extern nint SetThreadDpiAwarenessContext(nint context);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);
}
