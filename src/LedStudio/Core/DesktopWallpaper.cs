using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace LedStudio.Core;

/// <summary>Uno schermo collegato, con area in pixel reali.</summary>
public sealed record WallpaperMonitor(string Id, int Number, int Left, int Top, int Width, int Height)
{
    public string Label => $"Schermo {Number} · {Width}×{Height}";
}

/// <summary>Sfondo da ripristinare: immagine per schermo e modalità di adattamento di Windows.</summary>
public sealed class WallpaperBackup
{
    public int Position { get; set; }
    public Dictionary<string, string> Images { get; set; } = new();
}

/// <summary>Sfondo del desktop di Windows, schermo per schermo (COM <c>IDesktopWallpaper</c>).</summary>
public static class DesktopWallpaper
{
    private const int PositionFill = 4;

    /// <summary>Copie degli sfondi creati: Windows deve ritrovarli a ogni accesso.</summary>
    public static string Folder => Path.Combine(AppSettings.Folder, "wallpapers");

    public static bool IsOurs(string path) => path.StartsWith(Folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static T Use<T>(Func<IDesktopWallpaper, T> action)
    {
        return MonitorDpi.RealPixels(() =>
        {
            var com = (IDesktopWallpaper)new DesktopWallpaperClass();
            try { return action(com); }
            finally { Marshal.ReleaseComObject(com); }
        });
    }

    /// <summary>Schermi attivi; il primo è quello principale.</summary>
    public static List<WallpaperMonitor> Monitors() => Use(com =>
    {
        var found = new List<(string Id, Rect R)>();
        com.GetMonitorDevicePathCount(out uint count);
        for (uint i = 0; i < count; i++)
        {
            com.GetMonitorDevicePathAt(i, out string id);
            // gli schermi scollegati restano in elenco senza area
            if (com.GetMonitorRECT(id, out var r) == 0 && r.Right > r.Left && r.Bottom > r.Top) found.Add((id, r));
        }
        return found.OrderByDescending(m => m.R.Left == 0 && m.R.Top == 0).ThenBy(m => m.R.Left)
            .Select((m, i) => new WallpaperMonitor(m.Id, i + 1, m.R.Left, m.R.Top, m.R.Right - m.R.Left, m.R.Bottom - m.R.Top)).ToList();
    });

    /// <summary>File dello sfondo attuale, o la copia tenuta da Windows se l'originale non c'è più.</summary>
    public static string? Current(string monitorId)
    {
        string path = Use(com => com.GetWallpaper(monitorId, out string p) >= 0 ? p : "") ?? "";
        if (File.Exists(path)) return path;
        var copy = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper");
        return File.Exists(copy) ? copy : null;
    }

    public static WallpaperBackup Backup() => Use(com =>
    {
        var b = new WallpaperBackup();
        com.GetPosition(out int position);
        b.Position = position;
        foreach (var m in Monitors())
            if (com.GetWallpaper(m.Id, out string p) >= 0 && File.Exists(p)) b.Images[m.Id] = p;
        return b;
    });

    public static void Restore(WallpaperBackup backup) => Use(com =>
    {
        foreach (var (id, path) in backup.Images)
            if (File.Exists(path)) com.SetWallpaper(id, path); // uno schermo può essere stato scollegato
        com.SetPosition(backup.Position);
        return true;
    });

    /// <summary>Imposta le immagini già salvate, una per schermo.</summary>
    public static void Apply(IReadOnlyDictionary<string, string> images) => Use(com =>
    {
        foreach (var (id, path) in images) Marshal.ThrowExceptionForHR(com.SetWallpaper(id, path));
        Marshal.ThrowExceptionForHR(com.SetPosition(PositionFill));
        return true;
    });

    /// <summary>Elimina le copie non più usate da nessuno schermo.</summary>
    public static void CleanUp()
    {
        try
        {
            var used = Backup().Images.Values.ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var f in Directory.EnumerateFiles(Folder, "sfondo-*.png"))
                if (!used.Contains(f)) File.Delete(f);
        }
        catch (Exception ex) { Log.Write("Sfondo: pulizia non riuscita: " + ex.Message); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [ComImport, Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD")]
    private class DesktopWallpaperClass { }

    // solo i primi metodi della vtable, nell'ordine di shobjidl_core.h
    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDesktopWallpaper
    {
        [PreserveSig] int SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorId, [MarshalAs(UnmanagedType.LPWStr)] string path);
        [PreserveSig] int GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorId, [MarshalAs(UnmanagedType.LPWStr)] out string path);
        [PreserveSig] int GetMonitorDevicePathAt(uint index, [MarshalAs(UnmanagedType.LPWStr)] out string monitorId);
        [PreserveSig] int GetMonitorDevicePathCount(out uint count);
        [PreserveSig] int GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitorId, out Rect rect);
        [PreserveSig] int SetBackgroundColor(uint color);
        [PreserveSig] int GetBackgroundColor(out uint color);
        [PreserveSig] int SetPosition(int position);
        [PreserveSig] int GetPosition(out int position);
    }
}
