using System;
using System.Globalization;
using System.Windows.Data;

namespace LedStudio;

/// <summary>Glifi Segoe Fluent Icons / MDL2 per tipi di dispositivo e categorie hardware.</summary>
public static class Icons
{
    public static string ForKind(string kind)
    {
        string k = kind.ToLowerInvariant();
        if (k.Contains("tastiera") || k.Contains("keypad")) return "";
        if (k.Contains("mouse") || k.Contains("tappetino")) return "";
        if (k.Contains("gamepad")) return "";
        if (k.Contains("cuffie") || k.Contains("audio")) return "";
        if (k.Contains("altoparlante")) return "";
        if (k.Contains("microfono")) return "";
        if (k.Contains("scheda video")) return "";
        if (k.Contains("scheda madre")) return "";
        if (k.Contains("ram") || k.Contains("archiviazione")) return "";
        if (k.Contains("dissipatore") || k.Contains("case")) return "";
        if (k.Contains("striscia") || k.Contains("luce")) return "";
        if (k.Contains("usb") || k.Contains("periferica")) return "";
        return "";
    }
}

/// <summary>Converte la categoria di <c>DetectedHardware</c> nel glifo da mostrare.</summary>
public sealed class CategoryIconConverter : IValueConverter
{
    public static readonly CategoryIconConverter Instance = new();
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => Icons.ForKind(value as string ?? "");
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
