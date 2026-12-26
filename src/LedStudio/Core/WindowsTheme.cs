using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace LedStudio.Core;

/// <summary>Aspetto di Windows che la pagina sa leggere e impostare.</summary>
public sealed record WindowsLook
{
    /// <summary>Barra delle applicazioni, Start e notifiche in chiaro.</summary>
    public bool SystemLight { get; init; }
    public bool AppsLight { get; init; }
    /// <summary>Colore principale: pulsanti, interruttori, evidenziazioni.</summary>
    public string Accent { get; init; } = "#0078D4";
    /// <summary>Colore proprio di Start e barra delle applicazioni; null = quello principale.</summary>
    public string? TaskbarColor { get; init; }
    /// <summary>Colore proprio di barre del titolo e bordi; null = quello principale.</summary>
    public string? TitleColor { get; init; }
    /// <summary>Windows sceglie da solo il colore dallo sfondo.</summary>
    public bool AutoAccent { get; init; }
    /// <summary>Colore su Start e barra delle applicazioni (Windows lo permette solo in scuro).</summary>
    public bool AccentOnTaskbar { get; init; }
    public bool AccentOnTitles { get; init; }
    public bool Transparency { get; init; } = true;
    public bool Animations { get; init; } = true;

    public Rgb AccentRgb => Rgb.TryParseHex(Accent, out var c) ? c : new Rgb(0, 120, 212);
    public Rgb TitleRgb => Rgb.TryParseHex(TitleColor, out var c) ? c : AccentRgb;
    /// <summary>Colore effettivo della barra: quello scelto, scurito quanto basta perché le scritte bianche si leggano.</summary>
    public Rgb TaskbarRgb => Rgb.TryParseHex(TaskbarColor, out var c) ? WindowsTheme.Readable(c) : WindowsTheme.Shades(AccentRgb)[5];
}

/// <summary>Un valore del registro (HKCU) com'era prima; <see cref="Kind"/> null = non esisteva.</summary>
public sealed record RegistryBackup(string Key, string Name, RegistryValueKind? Kind, string? Value)
{
    public static RegistryBackup Read(string key, string name)
    {
        using var k = Registry.CurrentUser.OpenSubKey(key);
        object? v = k?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (v is null) return new(key, name, null, null);
        var kind = k!.GetValueKind(name);
        return kind switch
        {
            RegistryValueKind.DWord => new(key, name, kind, ((int)v).ToString()),
            RegistryValueKind.Binary => new(key, name, kind, Convert.ToBase64String((byte[])v)),
            _ => new(key, name, kind, v.ToString()),
        };
    }

    public void Restore()
    {
        if (Kind is null)
        {
            using var old = Registry.CurrentUser.OpenSubKey(Key, true);
            old?.DeleteValue(Name, false);
            return;
        }
        using var k = Registry.CurrentUser.CreateSubKey(Key);
        object value = Kind switch
        {
            RegistryValueKind.DWord => int.Parse(Value!),
            RegistryValueKind.Binary => Convert.FromBase64String(Value!),
            _ => Value ?? "",
        };
        k.SetValue(Name, value, Kind.Value);
    }
}

/// <summary>Aspetto precedente, per «Ripristina».</summary>
public sealed class WindowsLookBackup
{
    public List<RegistryBackup> Values { get; set; } = new();
    public bool Animations { get; set; } = true;
}

/// <summary>
/// Tema di Windows: gli stessi valori che scrive Impostazioni › Personalizzazione › Colori, tutti dell'utente
/// corrente. Le app aperte vengono avvisate, non serve riavviare.
/// </summary>
public static class WindowsTheme
{
    private const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string Dwm = @"Software\Microsoft\Windows\DWM";
    private const string AccentKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent";
    private const string DesktopKey = @"Control Panel\Desktop";

    private static readonly (string Key, string Name)[] Touched =
    {
        (Personalize, "SystemUsesLightTheme"), (Personalize, "AppsUseLightTheme"), (Personalize, "EnableTransparency"),
        (Personalize, "ColorPrevalence"), (Dwm, "ColorPrevalence"), (Dwm, "AccentColor"), (Dwm, "ColorizationColor"),
        (Dwm, "ColorizationAfterglow"), (AccentKey, "AccentPalette"), (AccentKey, "StartColorMenu"),
        (AccentKey, "AccentColorMenu"), (DesktopKey, "AutoColorization"),
    };

    private static int Get(string key, string name, int fallback)
    {
        using var k = Registry.CurrentUser.OpenSubKey(key);
        return k?.GetValue(name) switch { int i => i, string s when int.TryParse(s, out int i) => i, _ => fallback };
    }

    /// <param name="taskbarColor">Colore della barra applicato l'ultima volta: Windows conserva solo la tavolozza, da cui
    /// non si capisce se era una scelta a parte. Vale se la tavolozza lo contiene ancora.</param>
    public static WindowsLook Read(string? taskbarColor = null)
    {
        static string Hex(int abgr) => new Rgb((byte)abgr, (byte)(abgr >> 8), (byte)(abgr >> 16)).ToHex();
        int title = Get(Dwm, "AccentColor", unchecked((int)0xFFD47800)), accent = Get(AccentKey, "AccentColorMenu", title);
        using var k = Registry.CurrentUser.OpenSubKey(AccentKey);
        bool own = Rgb.TryParseHex(taskbarColor, out var bar) && k?.GetValue("AccentPalette") is byte[] { Length: 32 } p
                   && new Rgb(p[20], p[21], p[22]) == Readable(bar);
        return new WindowsLook
        {
            TaskbarColor = own ? taskbarColor : null,
            TitleColor = Hex(title) == Hex(accent) ? null : Hex(title),
            SystemLight = Get(Personalize, "SystemUsesLightTheme", 1) != 0,
            AppsLight = Get(Personalize, "AppsUseLightTheme", 1) != 0,
            Transparency = Get(Personalize, "EnableTransparency", 1) != 0,
            AccentOnTaskbar = Get(Personalize, "ColorPrevalence", 0) != 0,
            AccentOnTitles = Get(Dwm, "ColorPrevalence", 0) != 0,
            Accent = Hex(accent),
            AutoAccent = Get(DesktopKey, "AutoColorization", 0) != 0,
            Animations = GetAnimations(),
        };
    }

    public static WindowsLookBackup Backup() => new()
    {
        Values = Touched.Select(t => RegistryBackup.Read(t.Key, t.Name)).ToList(),
        Animations = GetAnimations(),
    };

    /// <summary>Scrive solo ciò che cambia davvero. Può durare qualche istante: chiamare fuori dal thread della finestra.</summary>
    public static void Apply(WindowsLook look)
    {
        var now = Read(look.TaskbarColor);
        using (var k = Registry.CurrentUser.CreateSubKey(Personalize))
        {
            k.SetValue("SystemUsesLightTheme", look.SystemLight ? 1 : 0, RegistryValueKind.DWord);
            k.SetValue("AppsUseLightTheme", look.AppsLight ? 1 : 0, RegistryValueKind.DWord);
            k.SetValue("EnableTransparency", look.Transparency ? 1 : 0, RegistryValueKind.DWord);
            k.SetValue("ColorPrevalence", look.AccentOnTaskbar && !look.SystemLight ? 1 : 0, RegistryValueKind.DWord);
        }
        using (var k = Registry.CurrentUser.CreateSubKey(Dwm))
            k.SetValue("ColorPrevalence", look.AccentOnTitles ? 1 : 0, RegistryValueKind.DWord);

        if (look.AutoAccent != now.AutoAccent)
            using (var k = Registry.CurrentUser.CreateSubKey(DesktopKey))
                k.SetValue("AutoColorization", look.AutoAccent ? 1 : 0, RegistryValueKind.DWord);
        bool newAccent = look.AccentRgb != now.AccentRgb;
        if (newAccent || look.TaskbarRgb != PaletteColor(5)) WritePalette(look, newAccent);
        if (look.TitleRgb != Read().TitleRgb) WriteTitles(look.TitleRgb);
        if (look.Animations != now.Animations) SetAnimations(look.Animations);
        NotifyApps();
    }

    public static void Restore(WindowsLookBackup backup)
    {
        foreach (var v in backup.Values) v.Restore();
        if (backup.Values.Any(v => v.Name == "AccentColorMenu" && v.Kind == RegistryValueKind.DWord))
        {
            ReloadAccent();
            foreach (var v in backup.Values.Where(v => v.Key == Dwm)) v.Restore(); // Windows li ha appena riscritti
        }
        if (GetAnimations() != backup.Animations) SetAnimations(backup.Animations);
        NotifyApps();
    }

    private static int Abgr(Rgb v) => unchecked((int)(0xFF000000u | (uint)(v.B << 16 | v.G << 8 | v.R)));

    private static Rgb? PaletteColor(int index)
    {
        using var k = Registry.CurrentUser.OpenSubKey(AccentKey);
        return k?.GetValue("AccentPalette") is byte[] { Length: 32 } p ? new Rgb(p[index * 4], p[index * 4 + 1], p[index * 4 + 2]) : null;
    }

    /// <summary>
    /// Tavolozza: 7 tonalità R G B 0, poi una voce che Windows gestisce per conto suo e si conserva. La voce 5 è lo
    /// sfondo di barra e Start, le altre pulsanti e dettagli: per questo la barra può avere un colore suo.
    /// </summary>
    private static void WritePalette(WindowsLook look, bool newAccent)
    {
        using (var k = Registry.CurrentUser.CreateSubKey(AccentKey))
        {
            var old = k.GetValue("AccentPalette") as byte[];
            bool valid = old is { Length: 32 };
            var palette = valid ? (byte[])old!.Clone() : new byte[32];
            var shades = Shades(look.AccentRgb);
            shades[5] = look.TaskbarRgb;
            for (int i = 0; i < 7; i++)
                if (newAccent || !valid || i == 5)
                    (palette[i * 4], palette[i * 4 + 1], palette[i * 4 + 2], palette[i * 4 + 3]) = (shades[i].R, shades[i].G, shades[i].B, 0);
            k.SetValue("AccentPalette", palette, RegistryValueKind.Binary);
            k.SetValue("AccentColorMenu", Abgr(look.AccentRgb), RegistryValueKind.DWord);
            if (newAccent) k.SetValue("StartColorMenu", Abgr(shades[4]), RegistryValueKind.DWord);
        }
        ReloadAccent();
    }

    /// <summary>
    /// La barra rilegge la tavolozza solo se il colore principale cambia sia in AccentColorMenu sia nella voce 3: si passa
    /// per un attimo da un blu diverso di un'unità, invisibile. Windows copia poi il colore principale in quello dei
    /// titoli, che va quindi scritto dopo.
    /// </summary>
    private static void ReloadAccent()
    {
        using var k = Registry.CurrentUser.CreateSubKey(AccentKey);
        if (k.GetValue("AccentPalette") is not byte[] { Length: 32 } palette || k.GetValue("AccentColorMenu") is not int accent) return;
        var nudged = (byte[])palette.Clone();
        nudged[14] ^= 1;
        foreach (var (colors, value) in new[] { (nudged, accent ^ 0x00010000), (palette, accent) })
        {
            k.SetValue("AccentPalette", colors, RegistryValueKind.Binary);
            k.SetValue("AccentColorMenu", value, RegistryValueKind.DWord);
            NotifyApps();
            for (int i = 0; i < 20 && Get(Dwm, "AccentColor", 0) != value; i++) Thread.Sleep(50);
        }
    }

    private static void WriteTitles(Rgb c)
    {
        using var k = Registry.CurrentUser.CreateSubKey(Dwm);
        int argb = unchecked((int)(0xC4000000u | (uint)(c.R << 16 | c.G << 8 | c.B)));
        k.SetValue("AccentColor", Abgr(c), RegistryValueKind.DWord);
        k.SetValue("ColorizationColor", argb, RegistryValueKind.DWord);
        k.SetValue("ColorizationAfterglow", argb, RegistryValueKind.DWord);
    }

    /// <summary>Scurisce un colore troppo chiaro per le scritte bianche della barra.</summary>
    public static Rgb Readable(Rgb c)
    {
        double luma = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
        return luma > 140 ? c.Scale(140 / luma) : c;
    }

    /// <summary>Tonalità del colore come nella tavolozza di Windows: 3 più chiare, il colore, 3 più scure.</summary>
    public static Rgb[] Shades(Rgb c) => new[]
    {
        Rgb.Lerp(c, Rgb.White, 0.55), Rgb.Lerp(c, Rgb.White, 0.36), Rgb.Lerp(c, Rgb.White, 0.14), c,
        c.Scale(0.86), c.Scale(0.6), c.Scale(0.37),
    };

    private static void NotifyApps()
    {
        SendMessageTimeout(0xFFFF, 0x001A, 0, "ImmersiveColorSet", 0x0002, 300, out _); // WM_SETTINGCHANGE, ABORTIFHUNG
        int argb = Get(Dwm, "ColorizationColor", 0);
        SendNotifyMessage(0xFFFF, 0x0320, argb, 0); // WM_DWMCOLORIZATIONCOLORCHANGED
    }

    private static bool GetAnimations() => !SystemParametersInfo(0x1042, 0, out int on, 0) || on != 0;

    private static void SetAnimations(bool on) => SystemParametersInfoSet(0x1043, 0, on ? 1 : 0, 3); // salva e avvisa

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint SendMessageTimeout(nint window, uint message, nint w, string l, uint flags, uint timeout, out nint result);
    [DllImport("user32.dll")] private static extern bool SendNotifyMessage(nint window, uint message, nint w, nint l);
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] private static extern bool SystemParametersInfo(uint action, uint param, out int value, uint flags);
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] private static extern bool SystemParametersInfoSet(uint action, uint param, nint value, uint flags);
}
