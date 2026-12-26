using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LedStudio.Core;

namespace LedStudio;

/// <summary>Scelta di un colore: campioni pronti, cursori e codice esadecimale.</summary>
public partial class ColorPicker : UserControl
{
    private bool _syncing;
    private Rgb _color = new(0, 120, 212);

    /// <summary>L'utente ha scelto un colore (non scatta impostando <see cref="Color"/>).</summary>
    public event Action<Rgb>? Picked;

    public ColorPicker()
    {
        InitializeComponent();
        Sync();
    }

    public Rgb Color
    {
        get => _color;
        set { if (value != _color) { _color = value; Sync(); } }
    }

    public void SetSwatches(IEnumerable<(Rgb Color, string Hint)> colors)
    {
        Swatches.Children.Clear();
        foreach (var (c, hint) in colors)
        {
            var b = new Button
            {
                Width = 28, Height = 28, Padding = new Thickness(0), Margin = new Thickness(0, 0, 7, 7), BorderThickness = new Thickness(0),
                Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(c.R, c.G, c.B)), ToolTip = hint
            };
            System.Windows.Automation.AutomationProperties.SetName(b, hint);
            b.Click += (_, _) => Pick(c);
            Swatches.Children.Add(b);
        }
    }

    private void Pick(Rgb c)
    {
        Color = c;
        Picked?.Invoke(c);
    }

    private void Sync()
    {
        _syncing = true;
        var (h, s, v) = _color.ToHsv();
        if (s > 0.001 && v > 0.001) Hue.Value = h; // i grigi non hanno tonalità: si conserva l'ultima
        Sat.Value = s;
        Val.Value = v;
        Hex.Text = _color.ToHex();
        ShowSample();
        _syncing = false;
    }

    private void ShowSample() => Sample.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(_color.R, _color.G, _color.B));

    private void Slider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_syncing || !IsInitialized) return;
        _color = Rgb.FromHsv(Hue.Value, Sat.Value, Val.Value); // senza Sync: gli arrotondamenti sposterebbero i cursori
        Hex.Text = _color.ToHex();
        ShowSample();
        Picked?.Invoke(_color);
    }

    private void Hex_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Hex_Commit(sender, e);
    }

    private void Hex_Commit(object sender, RoutedEventArgs e)
    {
        if (Rgb.TryParseHex(Hex.Text, out var c) && c != _color) Pick(c);
        else Hex.Text = _color.ToHex();
    }
}
