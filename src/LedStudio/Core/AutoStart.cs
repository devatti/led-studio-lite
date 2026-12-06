using System;
using Microsoft.Win32;

namespace LedStudio.Core;

/// <summary>
/// Avvio automatico all'accesso tramite HKCU\...\Run. L'app parte con --tray:
/// nessuna finestra, solo l'icona nell'area di notifica e gli effetti in background.
/// L'installer scrive lo stesso valore (nome "LedStudio").
/// </summary>
public static class AutoStart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "LedStudio";

    public static string Command => $"\"{Environment.ProcessPath}\" --tray";

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) is string;
        }
    }

    public static void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) key.SetValue(ValueName, Command);
        else key.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    /// <summary>Se l'avvio automatico è attivo, aggiorna il percorso (es. dopo uno spostamento dell'exe).</summary>
    public static void RefreshPath()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (key?.GetValue(ValueName) is string current && !string.Equals(current, Command, StringComparison.OrdinalIgnoreCase))
                key.SetValue(ValueName, Command);
        }
        catch { }
    }
}
