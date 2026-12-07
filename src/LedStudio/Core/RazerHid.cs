using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace LedStudio.Core;

/// <summary>
/// Salvataggio dell'effetto «a riposo» nella memoria delle periferiche Razer.
/// OpenRGB manda alle Razer ogni modalità con <c>RAZER_STORAGE_NO_SAVE</c>: l'effetto resta solo finché la
/// periferica è alimentata, e all'accensione del PC il firmware riprende l'ultimo effetto salvato (che può
/// anche essere «spento» o il fotogramma personalizzato, vuoto). Qui lo stesso comando viene mandato
/// direttamente via HID con il flag di salvataggio, così il colore resta anche a PC spento e riacceso.
/// Funziona senza OpenRGB, quindi anche allo spegnimento quando il server è già chiuso.
/// </summary>
public static class RazerHid
{
    private const ushort RazerVid = 0x1532;
    private const byte StorageSave = 0x01;
    private const byte LedBacklight = 0x05;

    /// <summary>Periferiche note (dai dati di OpenRGB, RazerDevices.cpp): nome OpenRGB → PID, transaction id.</summary>
    private sealed record Model(string Name, ushort Pid, byte TransactionId, params byte[] LedIds);

    private static readonly Model[] Models =
    {
        new("Razer Cynosa Chroma", 0x022A, 0x3F, LedBacklight),
        new("Razer DeathAdder Elite", 0x005C, 0x3F, 0x01, 0x04), // rotella e logo: con il LED id 0 di OpenRGB il salvataggio non vale
    };

    private static Model? Find(string deviceName) =>
        Models.FirstOrDefault(m => string.Equals(m.Name, deviceName, StringComparison.OrdinalIgnoreCase));

    /// <summary>Vero se per questo dispositivo OpenRGB l'effetto può essere salvato nella periferica.</summary>
    public static bool CanPersist(string deviceName) => Find(deviceName) is not null;

    /// <summary>
    /// Salva nella periferica effetto e luminosità piena (e li attiva subito). Falso se non riuscito.
    /// Va chiamato dopo un eventuale comando di OpenRGB, perché lo sostituisce.
    /// </summary>
    public static bool Persist(string deviceName, IdleEffect fx, Rgb color)
    {
        var m = Find(deviceName);
        if (m is null) return false;

        foreach (var path in DevicePaths(m.Pid))
        {
            using var h = CreateFile(path, 0, FileShareRead | FileShareWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
            if (h.IsInvalid) continue;
            bool ok = true;
            foreach (var led in m.LedIds)
            {
                // matrice estesa: classe 0x0F, comando 0x04 = luminosità, 0x02 = effetto [storage, led, id effetto, ...]
                if (!Send(h, m, 0x0F, 0x04, new byte[] { StorageSave, led, 0xFF })) { ok = false; break; }
                System.Threading.Thread.Sleep(15);
                if (!Send(h, m, 0x0F, 0x02, EffectArgs(led, fx, color))) { ok = false; break; }
                System.Threading.Thread.Sleep(15);
            }
            if (ok) return true; // altrimenti interfaccia senza il canale di controllo Razer: si prova la successiva
        }
        return false;
    }

    private static byte[] EffectArgs(byte led, IdleEffect fx, Rgb color) => fx switch
    {
        IdleEffect.Static => new byte[] { StorageSave, led, 0x01, 0x00, 0x00, 0x01, color.R, color.G, color.B },
        IdleEffect.Breathing => new byte[] { StorageSave, led, 0x02, 0x01, 0x00, 0x01, color.R, color.G, color.B },
        IdleEffect.Rainbow => new byte[] { StorageSave, led, 0x03, 0x00, 0x00, 0x00 },
        _ => new byte[] { StorageSave, led, 0x00, 0x00, 0x00, 0x00 },
    };

    /// <summary>Rapporto feature Razer da 91 byte (id 0 + 90), CRC = XOR dei byte 3..88.</summary>
    private static bool Send(SafeFileHandle h, Model m, byte cmdClass, byte cmdId, byte[] args)
    {
        var r = new byte[91];
        r[2] = m.TransactionId;
        r[6] = (byte)args.Length;
        r[7] = cmdClass;
        r[8] = cmdId;
        Array.Copy(args, 0, r, 9, args.Length);
        byte crc = 0;
        for (int i = 3; i < 89; i++) crc ^= r[i];
        r[89] = crc;
        if (!HidD_SetFeature(h, r, r.Length)) return false;
        // risposta: byte 1 = stato (2 = eseguito, 1 = occupato, 3 = errore, 5 = non supportato)
        // (alcuni mouse restituiscono ancora la risposta al comando precedente: si aspetta quella giusta)
        for (int attempt = 0; attempt < 10; attempt++)
        {
            System.Threading.Thread.Sleep(10);
            var resp = new byte[91];
            if (!HidD_GetFeature(h, resp, resp.Length)) return true; // risposta non leggibile: comando comunque inviato
            if (resp[1] == 0x01 || resp[7] != cmdClass || resp[8] != cmdId) continue;
            return resp[1] == 0x02;
        }
        return false;
    }

    /// <summary>Percorsi HID della periferica; prima l'interfaccia 0, quella di controllo sulle tastiere.</summary>
    private static List<string> DevicePaths(ushort pid)
    {
        var result = new List<string>();
        string tag = $"vid_{RazerVid:x4}&pid_{pid:x4}";
        HidD_GetHidGuid(out var guid);
        var set = SetupDiGetClassDevs(ref guid, IntPtr.Zero, IntPtr.Zero, DigcfPresent | DigcfDeviceInterface);
        if (set == new IntPtr(-1)) return result;
        try
        {
            var data = new SpDeviceInterfaceData { cbSize = Marshal.SizeOf<SpDeviceInterfaceData>() };
            for (uint i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref data); i++)
            {
                SetupDiGetDeviceInterfaceDetail(set, ref data, IntPtr.Zero, 0, out int size, IntPtr.Zero);
                if (size <= 0) continue;
                var buf = Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6); // cbSize di SP_DEVICE_INTERFACE_DETAIL_DATA_W
                    if (!SetupDiGetDeviceInterfaceDetail(set, ref data, buf, size, out _, IntPtr.Zero)) continue;
                    var path = Marshal.PtrToStringUni(buf + 4);
                    if (path is not null && path.Contains(tag, StringComparison.OrdinalIgnoreCase)) result.Add(path);
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
        return result.OrderBy(p => p.Contains("&mi_00", StringComparison.OrdinalIgnoreCase) ? 0 : 1).ToList();
    }

    private const uint FileShareRead = 1, FileShareWrite = 2, OpenExisting = 3;
    private const int DigcfPresent = 2, DigcfDeviceInterface = 0x10;

    [StructLayout(LayoutKind.Sequential)]
    private struct SpDeviceInterfaceData
    {
        public int cbSize;
        public Guid InterfaceClassGuid;
        public int Flags;
        public IntPtr Reserved;
    }

    [DllImport("hid.dll")] private static extern void HidD_GetHidGuid(out Guid guid);
    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_SetFeature(SafeFileHandle h, byte[] buffer, int length);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_GetFeature(SafeFileHandle h, byte[] buffer, int length);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, int flags);
    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr devInfo, ref Guid guid, uint index, ref SpDeviceInterfaceData data);
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref SpDeviceInterfaceData data, IntPtr detail, int detailSize, out int requiredSize, IntPtr devInfo);
    [DllImport("setupapi.dll")] private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
}
