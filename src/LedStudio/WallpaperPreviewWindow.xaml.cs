using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using LedStudio.Core;

namespace LedStudio;

/// <summary>Anteprima dello sfondo a schermo intero, sullo schermo di destinazione. Restituisce true con «Applica».</summary>
public partial class WallpaperPreviewWindow : Window
{
    private readonly BitmapSource _before, _after;

    public WallpaperPreviewWindow(WallpaperMonitor monitor, BitmapSource before, BitmapSource after)
    {
        InitializeComponent();
        _before = before;
        _after = after;
        Picture.Source = after;
        SourceInitialized += (_, _) => MonitorDpi.Place(new WindowInteropHelper(this).Handle, monitor);
    }

    private void Apply_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    private void Compare_Down(object sender, MouseButtonEventArgs e) => Picture.Source = _before;

    private void Compare_Up(object sender, MouseEventArgs e) => Picture.Source = _after;

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.P) Picture.Source = _before;
    }

    private void Window_KeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.P) Picture.Source = _after;
    }
}
