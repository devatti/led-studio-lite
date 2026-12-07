using System;
using System.IO;

namespace LedStudio.Core;

/// <summary>
/// Registro minimo in <c>%APPDATA%\LedStudio\ledstudio.log</c> per gli eventi difficili da osservare
/// (uscita, spegnimento del PC). Non solleva mai eccezioni; oltre 256 KB riparte da zero.
/// </summary>
public static class Log
{
    private static readonly object Gate = new();
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LedStudio", "ledstudio.log");

    public static void Write(string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                var fi = new FileInfo(FilePath);
                if (fi.Exists && fi.Length > 256 * 1024) fi.Delete();
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  {message}{Environment.NewLine}");
            }
        }
        catch { }
    }
}
