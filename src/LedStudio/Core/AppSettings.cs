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

    public string OpenRgbHost { get; set; } = "127.0.0.1";
    public int OpenRgbPort { get; set; } = 6742;
    public string? OpenRgbPath { get; set; }
    public bool LaunchOpenRgb { get; set; } = true;

    public bool TrayHintShown { get; set; }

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
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Json) ?? new AppSettings();
        }
        catch { /* file corrotto: si riparte dai valori predefiniti */ }
        return new AppSettings();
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
