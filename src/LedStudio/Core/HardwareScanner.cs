using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Text.RegularExpressions;

namespace LedStudio.Core;

/// <summary>
/// Rileva via WMI l'hardware del PC che può avere illuminazione RGB (scheda madre, GPU, RAM,
/// periferiche USB di produttori RGB). Serve a mostrare cosa c'è nel sistema anche quando
/// non è ancora controllabile (es. OpenRGB non installato).
/// </summary>
public static class HardwareScanner
{
    private static readonly Dictionary<string, string> RgbUsbVendors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["1B1C"] = "Corsair", ["1532"] = "Razer", ["046D"] = "Logitech", ["1038"] = "SteelSeries",
        ["0B05"] = "ASUS", ["1462"] = "MSI", ["1E71"] = "NZXT", ["0951"] = "HyperX", ["03F0"] = "HyperX/HP",
        ["2516"] = "Cooler Master", ["048D"] = "ITE (RGB Fusion / controller RGB)", ["1044"] = "Gigabyte",
        ["26CE"] = "ASRock", ["1E7D"] = "ROCCAT", ["0CF2"] = "Lian Li", ["3633"] = "Thermaltake",
        ["264A"] = "Thermaltake", ["1CBE"] = "Lian Li / EVision", ["320F"] = "Glorious", ["258A"] = "Redragon / Sinowealth",
        ["2EA8"] = "Patriot Viper", ["0E8D"] = "MediaTek", ["3842"] = "EVGA", ["0416"] = "Winbond (Lian Li)",
    };

    public static List<DetectedHardware> Scan()
    {
        var list = new List<DetectedHardware>();
        TryAdd(list, ScanBoard);
        TryAdd(list, ScanGpu);
        TryAdd(list, ScanRam);
        TryAdd(list, ScanUsb);
        return list;
    }

    private static void TryAdd(List<DetectedHardware> list, Func<IEnumerable<DetectedHardware>> scan)
    {
        try { list.AddRange(scan()); } catch { }
    }

    private static IEnumerable<ManagementBaseObject> Query(string wql)
    {
        using var searcher = new ManagementObjectSearcher(wql);
        foreach (var o in searcher.Get()) yield return o;
    }

    private static string S(ManagementBaseObject o, string prop) => (o[prop]?.ToString() ?? "").Trim();

    private static IEnumerable<DetectedHardware> ScanBoard()
    {
        foreach (var o in Query("SELECT Manufacturer, Product FROM Win32_BaseBoard"))
        {
            string vendor = S(o, "Manufacturer"), product = S(o, "Product");
            string v = vendor.ToUpperInvariant();
            string note =
                v.Contains("ASUS") ? "RGB integrato (Aura Sync) — controllabile via OpenRGB" :
                v.Contains("MICRO-STAR") || v.Contains("MSI") ? "RGB integrato (Mystic Light) — controllabile via OpenRGB" :
                v.Contains("GIGABYTE") ? "RGB integrato (RGB Fusion) — controllabile via OpenRGB" :
                v.Contains("ASROCK") ? "RGB integrato (Polychrome) — controllabile via OpenRGB" :
                "Header RGB eventuali controllabili via OpenRGB";
            yield return new DetectedHardware("Scheda madre", product, vendor, note);
        }
    }

    private static IEnumerable<DetectedHardware> ScanGpu()
    {
        foreach (var o in Query("SELECT Name, AdapterCompatibility, PNPDeviceID FROM Win32_VideoController"))
        {
            string name = S(o, "Name");
            if (name.Contains("Basic Display", StringComparison.OrdinalIgnoreCase) || name.Contains("Remote", StringComparison.OrdinalIgnoreCase)) continue;
            string pnp = S(o, "PNPDeviceID");
            bool integrated = name.Contains("UHD", StringComparison.OrdinalIgnoreCase) || name.Contains("Iris", StringComparison.OrdinalIgnoreCase)
                              || Regex.IsMatch(name, @"Radeon\(TM\) Graphics|Radeon Graphics$", RegexOptions.IgnoreCase);
            string note = integrated ? "Grafica integrata (senza LED)" : "Se ha LED, controllabile via OpenRGB (dipende dal modello)";
            var sub = Regex.Match(pnp, @"SUBSYS_[0-9A-F]{4}([0-9A-F]{4})", RegexOptions.IgnoreCase);
            string vendor = S(o, "AdapterCompatibility");
            if (sub.Success && RgbUsbVendors.TryGetValue(sub.Groups[1].Value, out var boardVendor)) vendor += $" · scheda {boardVendor}";
            yield return new DetectedHardware("Scheda video", name, vendor, note);
        }
    }

    private static IEnumerable<DetectedHardware> ScanRam()
    {
        var modules = Query("SELECT Manufacturer, PartNumber, Capacity, DeviceLocator FROM Win32_PhysicalMemory").ToList();
        foreach (var o in modules)
        {
            string vendor = S(o, "Manufacturer"), part = S(o, "PartNumber");
            string p = part.ToUpperInvariant();
            bool rgb = Regex.IsMatch(p, @"^CM[GHTW]") || p.Contains("TZR") || p.Contains("TZ5R") || p.Contains("RGB")
                       || Regex.IsMatch(p, @"^KF\d{3,4}C\d+[A-Z]*A") || p.StartsWith("AX4U") && p.Contains("R") || p.StartsWith("AX5U");
            string size = ulong.TryParse(S(o, "Capacity"), out var cap) ? $"{cap / (1024 * 1024 * 1024)} GB" : "";
            yield return new DetectedHardware("RAM", $"{part} {size} ({S(o, "DeviceLocator")})".Trim(), vendor,
                rgb ? "Modulo RGB probabile — controllabile via OpenRGB (richiede admin)" : "Probabilmente senza LED");
        }
    }

    private static IEnumerable<DetectedHardware> ScanUsb()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var o in Query("SELECT Name, PNPDeviceID, PNPClass FROM Win32_PnPEntity WHERE PNPDeviceID LIKE 'USB\\\\VID_%' OR PNPDeviceID LIKE 'HID\\\\VID_%'"))
        {
            string pnp = S(o, "PNPDeviceID");
            var m = Regex.Match(pnp, @"VID_([0-9A-F]{4})&PID_([0-9A-F]{4})", RegexOptions.IgnoreCase);
            if (!m.Success || !RgbUsbVendors.TryGetValue(m.Groups[1].Value, out var vendor)) continue;
            if (!seen.Add(m.Groups[1].Value + ":" + m.Groups[2].Value)) continue;
            string name = S(o, "Name");
            if (name.Length == 0 || name.StartsWith("USB Composite", StringComparison.OrdinalIgnoreCase)
                || name.Contains("Hub", StringComparison.OrdinalIgnoreCase)) name = $"Dispositivo USB {m.Groups[1].Value}:{m.Groups[2].Value}";
            string cls = S(o, "PNPClass");
            string category = cls switch
            {
                "Keyboard" => "Tastiera", "Mouse" => "Mouse", "AudioEndpoint" or "MEDIA" => "Audio",
                _ => "Periferica USB"
            };
            yield return new DetectedHardware(category, name, vendor,
                "Produttore con prodotti RGB — controllabile via OpenRGB o Illuminazione dinamica se supportato");
        }
    }
}
