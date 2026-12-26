using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LedStudio.Core;

/// <summary>Impostazioni persistenti in %APPDATA%\LedStudio\settings.json.</summary>
public sealed class AppSettings
{
    public EffectKind Effect { get; set; } = EffectKind.Rainbow;
    /// <summary>Ultimo effetto acceso, ripristinato quando si riaccendono i LED dalla tray.</summary>
    public EffectKind LastOnEffect { get; set; } = EffectKind.Rainbow;
    public string Color1 { get; set; } = "#00A0FF";
    public string Color2 { get; set; } = "#FF0060";
    /// <summary>Velocità effetto 0..1.</summary>
    public double Speed { get; set; } = 0.4;
    /// <summary>Luminosità 0..1.</summary>
    public double Brightness { get; set; } = 1.0;
    public List<string> DisabledDevices { get; set; } = new();

    /// <summary>LED configurati per le zone ridimensionabili, chiave "<id dispositivo>#<indice zona>".</summary>
    public Dictionary<string, ZoneConfig> Zones { get; set; } = new();

    /// <summary>Preset salvati dall'utente (all'inizio alcuni predefiniti, modificabili ed eliminabili).</summary>
    public List<LightPreset> Presets { get; set; } = new();
    public bool PresetsSeeded { get; set; }

    public string OpenRgbHost { get; set; } = "127.0.0.1";
    public int OpenRgbPort { get; set; } = 6742;
    public string? OpenRgbPath { get; set; }
    public bool LaunchOpenRgb { get; set; } = true;

    /// <summary>Usa l'SDK ASUS Aura di Armoury Crate (periferiche ASUS che OpenRGB non supporta).</summary>
    public bool UseAsusAura { get; set; } = true;

    /// <summary>Tema dell'interfaccia (id di <c>Themes.All</c>).</summary>
    public string Theme { get; set; } = "neon";

    /// <summary>Ultime scelte applicate nella pagina Sfondo e immagine di partenza.</summary>
    public WallpaperOptions Wallpaper { get; set; } = new();
    public string? WallpaperSource { get; set; }
    /// <summary>Sfondo che c'era prima del nostro, per «Ripristina».</summary>
    public WallpaperBackup? WallpaperBackup { get; set; }

    /// <summary>Filtro delle icone scelto e firma di quello applicato (vuota = icone originali).</summary>
    public IconTintOptions IconTint { get; set; } = new();
    public string? IconTintApplied { get; set; }
    /// <summary>Colore della barra delle applicazioni applicato a parte; null = segue quello di Windows.</summary>
    public string? WindowsTaskbarColor { get; set; }
    /// <summary>Colore del filtro in uso, per i programmi aperti; null = filtro spento.</summary>
    public string? IconTintColor { get; set; }
    /// <summary>Colori ed effetti di Windows prima della nostra prima modifica.</summary>
    public WindowsLookBackup? WindowsLookBackup { get; set; }

    public bool TrayHintShown { get; set; }

    /// <summary>All'uscita (e allo spegnimento del PC) lascia ai dispositivi un effetto hardware.</summary>
    public bool IdleEnabled { get; set; }
    public IdleEffect IdleEffect { get; set; } = IdleEffect.Static;
    public string IdleColor { get; set; } = "#00A0FF";
    [JsonIgnore] public Rgb IdleRgb => Rgb.TryParseHex(IdleColor, out var c) ? c : new Rgb(0, 160, 255);

    [JsonIgnore] public Rgb Primary => Rgb.TryParseHex(Color1, out var c) ? c : new Rgb(0, 160, 255);
    [JsonIgnore] public Rgb Secondary => Rgb.TryParseHex(Color2, out var c) ? c : new Rgb(255, 0, 96);

    public bool IsDisabled(string deviceId)
    {
        lock (DisabledDevices) return DisabledDevices.Contains(deviceId);
    }

    public static string ZoneKey(string deviceId, int zone) => $"{deviceId}#{zone}";

    public ZoneConfig? GetZone(string deviceId, int zone)
    {
        lock (DisabledDevices) return Zones.TryGetValue(ZoneKey(deviceId, zone), out var z) ? z : null;
    }

    public void SetZone(string deviceId, int zone, ZoneConfig config)
    {
        lock (DisabledDevices) Zones[ZoneKey(deviceId, zone)] = config;
    }

    public void SetEnabled(string deviceId, bool enabled)
    {
        lock (DisabledDevices)
        {
            DisabledDevices.Remove(deviceId);
            if (!enabled) DisabledDevices.Add(deviceId);
        }
    }

    private static AppSettings Seed(AppSettings s)
    {
        if (s.PresetsSeeded) return s;
        s.PresetsSeeded = true;
        LightPreset P(string name, EffectKind fx, string c1, string c2, double speed, double br = 1) =>
            new() { Name = name, Effect = fx, Color1 = c1, Color2 = c2, Speed = speed, Brightness = br };
        s.Presets.AddRange(new[]
        {
            P("Arcobaleno", EffectKind.Rainbow, "#00A0FF", "#FF0060", 0.4),
            P("Oceano", EffectKind.Wave, "#0050FF", "#00E0C0", 0.2),
            P("Tramonto", EffectKind.Gradient, "#FF3C00", "#9000FF", 0.4),
            P("Fuoco", EffectKind.Fire, "#FF4000", "#FFB400", 0.5),
            P("Aurora", EffectKind.Aurora, "#00FF80", "#9000FF", 0.3),
            P("Notte stellata", EffectKind.Twinkle, "#FFFFFF", "#0020A0", 0.4),
            P("Gaming rosso", EffectKind.Breathing, "#FF0020", "#FF0060", 0.5),
            P("Party", EffectKind.MusicBeatColor, "#00A0FF", "#FF0060", 0.6),
            P("Spettro musicale", EffectKind.MusicSpectrum, "#00A0FF", "#FF0060", 0.5),
            P("Lavoro (bianco caldo)", EffectKind.Static, "#FFC890", "#FF0060", 0.4, 0.6),
        });
        return s;
    }

    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LedStudio");
    private static string FilePath => Path.Combine(Folder, "settings.json");

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return Seed(JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Json) ?? new AppSettings());
        }
        catch { /* file corrotto: si riparte dai valori predefiniti */ }
        return Seed(new AppSettings());
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            string json;
            lock (DisabledDevices) json = JsonSerializer.Serialize(this, Json);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, json);
            File.Move(tmp, FilePath, overwrite: true);
        }
        catch { }
    }
}

/// <summary>Configurazione di un'uscita: LED totali, più il preset (es. modello di ventola) e la quantità scelti.</summary>
public sealed record ZoneConfig(int Leds, string? Preset = null, int Quantity = 0);

/// <summary>Un preset: effetto, colori, velocità e luminosità salvati con un nome.</summary>
public sealed class LightPreset
{
    public string Name { get; set; } = "";
    public EffectKind Effect { get; set; }
    public string Color1 { get; set; } = "#00A0FF";
    public string Color2 { get; set; } = "#FF0060";
    public double Speed { get; set; } = 0.4;
    public double Brightness { get; set; } = 1.0;

    public static LightPreset From(AppSettings s, string name) => new()
    {
        Name = name, Effect = s.Effect, Color1 = s.Color1, Color2 = s.Color2, Speed = s.Speed, Brightness = s.Brightness
    };

    public void ApplyTo(AppSettings s)
    {
        s.Effect = Effect;
        s.Color1 = Color1;
        s.Color2 = Color2;
        s.Speed = Speed;
        s.Brightness = Brightness;
    }

    /// <summary>True se le impostazioni correnti coincidono con il preset.</summary>
    public bool Matches(AppSettings s) =>
        s.Effect == Effect && string.Equals(s.Color1, Color1, StringComparison.OrdinalIgnoreCase)
        && string.Equals(s.Color2, Color2, StringComparison.OrdinalIgnoreCase)
        && Math.Abs(s.Speed - Speed) < 0.005 && Math.Abs(s.Brightness - Brightness) < 0.005;
}
