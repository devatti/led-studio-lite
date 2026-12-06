using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace LedStudio;

/// <summary>Un tema dell'interfaccia: sfondi, pannelli, testo e i due colori d'accento (gradiente neon).</summary>
public sealed record AppTheme(
    string Id, string Name, string Description,
    string Bg, string BgGlow, string PanelTop, string PanelBottom, string Panel2, string Input,
    string Border, string Text, string Muted, string Accent1, string Accent2, string[]? GradientStops = null);

/// <summary>
/// Temi disponibili e applicazione a runtime. Tutti i colori dell'interfaccia sono risorse dinamiche
/// (<c>DynamicResource</c>) di <see cref="Application.Resources"/>: <see cref="Apply"/> le sostituisce e
/// l'interfaccia si aggiorna subito. Chiavi: BgBrush, BgGlowBrush, PanelBrush, Panel2Brush, InputBrush,
/// BorderBrush, TextBrush, MutedBrush, AccentBrush, Accent2Brush, AccentGradient, AccentSoftBrush,
/// AccentColor, Accent2Color, OnAccentBrush, OkBrush, WarnBrush.
/// </summary>
public static class Themes
{
    public static readonly AppTheme[] All =
    {
        new("neon", "Neon", "Ciano e magenta, il classico da setup gaming",
            "#06070E", "#2200E5FF", "#141730", "#0C0E1D", "#171A33", "#0A0C18", "#262B52", "#EEF1FF", "#8B91BC", "#00E5FF", "#FF2BD6"),
        new("inferno", "Inferno", "Rosso e arancio, aggressivo",
            "#0A0606", "#26FF1E3C", "#1F1013", "#120A0B", "#24131A", "#0E0809", "#3A1C22", "#FFF1F0", "#B9908F", "#FF1E3C", "#FF8A00"),
        new("toxic", "Toxic", "Verde acido su nero",
            "#050906", "#1E39FF14", "#0F1C13", "#09110B", "#132317", "#070D08", "#1E3A25", "#EFFFF1", "#88AE91", "#39FF14", "#00FFA3"),
        new("synthwave", "Synthwave", "Viola e rosa anni '80",
            "#0A0514", "#269D4DFF", "#1B1033", "#100920", "#20143D", "#0B0617", "#35215E", "#F6EEFF", "#A391C6", "#9D4DFF", "#FF3D9A"),
        new("glacier", "Glacier", "Azzurro ghiaccio, pulito",
            "#05080E", "#1E7DD3FC", "#111B2B", "#0A111C", "#152234", "#070C14", "#223650", "#F0F8FF", "#8FA6BF", "#38BDF8", "#E0F2FE"),
        new("gold", "Oro", "Oro e ambra, elegante",
            "#090805", "#22FFC531", "#1D180D", "#110E07", "#231D10", "#0C0A05", "#3A3018", "#FFF8E8", "#B5A684", "#FFC531", "#FF7A00"),
        new("stealth", "Stealth", "Grigi e bianco, minimale",
            "#08080A", "#14FFFFFF", "#17171B", "#0F0F12", "#1C1C21", "#0B0B0D", "#2C2C33", "#F4F4F5", "#9A9AA5", "#E5E7EB", "#9CA3AF"),
        new("rgb", "RGB", "Tutto l'arcobaleno",
            "#06060C", "#22FF2BD6", "#151528", "#0D0D1A", "#191930", "#0A0A14", "#2A2A4A", "#F2F2FF", "#9393B8", "#FF3B6B", "#3B82FF",
            new[] { "#FF3B3B", "#FFB000", "#3BFF6B", "#00D5FF", "#7A5CFF", "#FF3BD5" }),
    };

    public static AppTheme Get(string? id) => All.FirstOrDefault(t => t.Id == id) ?? All[0];

    public static AppTheme Current { get; private set; } = All[0];

    public static event Action? Changed;

    public static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    private static SolidColorBrush B(string hex) { var b = new SolidColorBrush(C(hex)); b.Freeze(); return b; }

    public static LinearGradientBrush Gradient(AppTheme t, Point start, Point end)
    {
        var stops = t.GradientStops ?? new[] { t.Accent1, t.Accent2 };
        var g = new LinearGradientBrush { StartPoint = start, EndPoint = end };
        for (int i = 0; i < stops.Length; i++) g.GradientStops.Add(new GradientStop(C(stops[i]), stops.Length == 1 ? 0 : (double)i / (stops.Length - 1)));
        g.Freeze();
        return g;
    }

    public static void Apply(string? id)
    {
        var t = Get(id);
        Current = t;
        var r = Application.Current.Resources;
        r["BgBrush"] = B(t.Bg);
        var glow = new RadialGradientBrush(C(t.BgGlow), Colors.Transparent);
        glow.Freeze();
        r["BgGlowBrush"] = glow;
        var a2Glow = C(t.Accent2);
        var glow2 = new RadialGradientBrush(Color.FromArgb(C(t.BgGlow).A, a2Glow.R, a2Glow.G, a2Glow.B), Colors.Transparent);
        glow2.Freeze();
        r["BgGlow2Brush"] = glow2;
        var panel = new LinearGradientBrush(C(t.PanelTop), C(t.PanelBottom), 90);
        panel.Freeze();
        r["PanelBrush"] = panel;
        r["Panel2Brush"] = B(t.Panel2);
        r["InputBrush"] = B(t.Input);
        r["BorderBrush"] = B(t.Border);
        r["TextBrush"] = B(t.Text);
        r["MutedBrush"] = B(t.Muted);
        r["AccentBrush"] = B(t.Accent1);
        r["Accent2Brush"] = B(t.Accent2);
        r["AccentColor"] = C(t.Accent1);
        r["Accent2Color"] = C(t.Accent2);
        var a = C(t.Accent1);
        r["AccentSoftBrush"] = B($"#26{a.R:X2}{a.G:X2}{a.B:X2}");
        r["AccentGradient"] = Gradient(t, new Point(0, 0), new Point(1, 0));
        r["AccentGradientDiag"] = Gradient(t, new Point(0, 0), new Point(1, 1));
        // testo sopra il gradiente: scuro se l'accento è chiaro
        double lum = (0.2126 * a.R + 0.7152 * a.G + 0.0722 * a.B) / 255;
        r["OnAccentBrush"] = B(lum > 0.6 ? "#0A0A12" : "#FFFFFF");
        r["OkBrush"] = B("#4ADE80");
        r["WarnBrush"] = B("#FBBF24");
        Changed?.Invoke();
    }
}
