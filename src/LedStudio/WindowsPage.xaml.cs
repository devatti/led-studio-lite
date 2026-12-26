using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LedStudio.Core;

namespace LedStudio;

/// <summary>
/// Pagina «Windows»: modalità chiara/scura, colore, effetti e filtro delle icone. Le scelte si vedono su un desktop
/// in miniatura; Windows cambia solo con «Applica a Windows».
/// </summary>
public partial class WindowsPage : UserControl
{
    private static readonly (string Name, bool Light, string Accent, bool Taskbar, bool Icons, string? Bar, string? Title, string? IconColor)[] Presets =
    {
        ("Notte blu", false, "#0078D4", false, true, null, null, null),
        ("Neon", false, "#00C2D7", true, true, null, null, null),
        ("Ametista", false, "#8B5CF6", true, true, null, null, null),
        ("Foresta", false, "#2E9E5B", true, true, null, null, null),
        ("Tramonto", false, "#F7630C", true, true, null, null, null),
        ("Grafite", false, "#6B7280", false, true, null, null, null),
        ("Chiaro pulito", true, "#0078D4", false, false, null, null, null),
        ("Rosa chiaro", true, "#E3008C", false, true, null, null, null),
        ("Viola e blu", false, "#8B5CF6", true, true, "#1D4ED8", "#1D4ED8", "#8B5CF6"),
        ("Mare e corallo", false, "#FF7A59", true, true, "#0F5C6E", "#0F5C6E", "#FF7A59"),
    };

    private static readonly string[] Standard =
    {
        "#0078D4", "#00B7C3", "#10893E", "#7CB518", "#FFB900", "#F7630C", "#E81123", "#E3008C", "#8764B8", "#5B5FC7", "#6B7280",
    };

    private readonly App _app = App.Current;
    private WindowsLook _look = new(), _current = new();
    private IconTintOptions _icons = new();
    private List<(string Name, IconImage Icon, bool Taskbar)> _samples = new();
    private bool _syncing, _busy, _started, _comparing;

    private AppSettings S => _app.Settings;

    public WindowsPage()
    {
        InitializeComponent();
        foreach (var p in Presets)
        {
            var dots = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            foreach (var c in new[] { p.Accent, p.Bar }.OfType<string>()) dots.Children.Add(Dot(Parse(c)));
            var b = new Button
            {
                Margin = new Thickness(0, 0, 8, 8), Padding = new Thickness(12, 6, 12, 6),
                Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { dots, new TextBlock { Text = p.Name } } }
            };
            b.Click += (_, _) =>
            {
                _look = _look with { SystemLight = p.Light, AppsLight = p.Light, Accent = p.Accent, AutoAccent = false, AccentOnTaskbar = p.Taskbar, AccentOnTitles = p.Taskbar, TaskbarColor = p.Bar, TitleColor = p.Title };
                _icons = _icons with { Enabled = p.Icons, Color = p.IconColor };
                Changed();
            };
            Combos.Children.Add(b);
        }
        foreach (var (target, name, _) in TargetList)
        {
            var dot = Dot(default);
            dot.Margin = new Thickness(0, 0, 7, 0);
            var pill = new RadioButton
            {
                GroupName = "winTarget", Style = (Style)FindResource("Pill"), IsChecked = target == _target,
                Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { dot, new TextBlock { Text = name } } }
            };
            System.Windows.Automation.AutomationProperties.SetName(pill, name);
            pill.Checked += (_, _) => { if (_syncing) return; _target = target; Changed(); };
            _targets[target] = (pill, dot);
            Targets.Children.Add(pill);
        }
        Picker.Picked += PickColor;
        IsVisibleChanged += async (_, _) => { if (IsVisible) await OnShownAsync(); };
    }

    private enum Target { All, Taskbar, Titles, Buttons, Icons }

    private static readonly (Target Target, string Name, string Hint)[] TargetList =
    {
        (Target.All, "Tutto", "Lo stesso colore dappertutto. Per decidere quali icone cambiare scegli «Icone»."),
        (Target.Taskbar, "Barra e Start", "Lo sfondo della barra delle applicazioni e del menu Start. I colori molto chiari vengono scuriti, per leggere le scritte bianche."),
        (Target.Titles, "Titoli e bordi", "La barra del titolo e il bordo delle finestre. Alcuni programmi disegnano la propria."),
        (Target.Buttons, "Pulsanti", "Pulsanti, interruttori, collegamenti e segni sotto i programmi aperti."),
        (Target.Icons, "Icone", "La tonalità delle icone. Qui sotto scegli quali cambiare."),
    };

    private readonly Dictionary<Target, (RadioButton Pill, System.Windows.Shapes.Ellipse Dot)> _targets = new();
    private Target _target = Target.All;

    private static System.Windows.Shapes.Ellipse Dot(Rgb c) => new() { Width = 11, Height = 11, Margin = new Thickness(0, 0, 2, 0), Fill = Brush(c) };

    private Rgb ColorOf(Target t) => t switch
    {
        // senza un colore suo la barra ha una tonalità scura di quello principale
        Target.Taskbar => _look.TaskbarColor is { } bar ? Parse(bar) : _look.TaskbarRgb,
        Target.Titles => _look.TitleRgb,
        Target.Icons => IconColor,
        _ => _look.AccentRgb,
    };

    private void PickColor(Rgb c)
    {
        string hex = c.ToHex();
        switch (_target)
        {
            case Target.All:
                _look = _look with { Accent = hex, TaskbarColor = null, TitleColor = null };
                _icons = _icons with { Color = null };
                break;
            case Target.Taskbar: _look = _look with { TaskbarColor = hex, AccentOnTaskbar = true }; break;
            case Target.Titles: _look = _look with { TitleColor = hex, AccentOnTitles = true }; break;
            case Target.Icons: _icons = _icons with { Color = hex, Enabled = true }; break;
            case Target.Buttons:
                // gli altri componenti seguivano questo colore: restano com'erano
                _icons = _icons with { Color = IconColor.ToHex() };
                _look = _look with { TaskbarColor = _look.TaskbarColor ?? _look.TaskbarRgb.ToHex(), TitleColor = _look.TitleRgb.ToHex(), Accent = hex };
                break;
        }
        _look = _look with { AutoAccent = false };
        Changed();
    }

    private static Rgb Parse(string hex) => Rgb.TryParseHex(hex, out var c) ? c : new Rgb(0, 120, 212);
    private static SolidColorBrush Brush(Rgb c, double opacity = 1) => new(Color.FromArgb((byte)(opacity * 255), c.R, c.G, c.B));

    private Rgb IconColor => _icons.Color is null ? _look.AccentRgb : Parse(_icons.Color);

    private async Task OnShownAsync()
    {
        if (_busy) return;
        var now = WindowsTheme.Read(S.WindowsTaskbarColor);
        // si riparte da com'è Windows adesso, senza perdere scelte non ancora applicate
        if (!_started || now != _current)
        {
            _look = _current = now;
            if (!_started) _icons = S.IconTint;
        }
        bool first = !_started;
        _started = true;
        Changed();
        if (first) StatusText.Text = "Scegli una combinazione o i singoli colori.";
        try
        {
            if (first) _samples = await WindowsIcons.SamplesAsync();
            await LoadWallpaperAsync();
        }
        catch (Exception ex) { Log.Write("Windows: anteprima incompleta: " + ex.Message); }
        ShowPreview();
    }

    /// <summary>Sfondo vero dietro la miniatura, da cui arrivano anche i primi campioni di colore.</summary>
    private async Task LoadWallpaperAsync()
    {
        var monitors = DesktopWallpaper.Monitors();
        var path = monitors.Count > 0 ? DesktopWallpaper.Current(monitors[0].Id) : null;
        var swatches = new List<(Rgb, string)>();
        if (path is not null)
        {
            var (bitmap, palette) = await Task.Run(() =>
            {
                var img = WallpaperProcessor.Fit(PixelImage.Load(path), 800, 450, WallpaperFit.Fill, 0.5);
                return (img.ToBitmap(), WallpaperProcessor.Palette(img));
            });
            Mock.Background = new ImageBrush(bitmap) { Stretch = Stretch.UniformToFill };
            swatches.Add((palette.First, "Dallo sfondo"));
            swatches.Add((palette.Second, "Dallo sfondo"));
        }
        else Mock.Background = Brush(new Rgb(30, 50, 80));
        swatches.Add((S.Primary, "Colore 1 dei LED"));
        swatches.Add((S.Secondary, "Colore 2 dei LED"));
        swatches.AddRange(Standard.Select(h => (Parse(h), h)));
        Picker.SetSwatches(swatches);
    }

    // ---------- Scelte ----------

    private void Changed()
    {
        if (_look.TitleColor == _look.Accent) _look = _look with { TitleColor = null };
        if (_target == Target.Taskbar && _look.SystemLight) _target = Target.All;
        _syncing = true;
        (_look.SystemLight ? _look.AppsLight ? ModeLight : null : _look.AppsLight ? ModeMixed : ModeDark)?.SetCurrentValue(RadioButton.IsCheckedProperty, true);
        foreach (var (target, (pill, dot)) in _targets)
        {
            pill.IsChecked = target == _target;
            pill.IsEnabled = target != Target.Taskbar || !_look.SystemLight;
            dot.Fill = Brush(ColorOf(target));
        }
        bool off = _target switch
        {
            Target.Taskbar => !_look.AccentOnTaskbar,
            Target.Titles => !_look.AccentOnTitles,
            Target.Icons => !_icons.Enabled,
            _ => false,
        };
        TargetHint.Text = off ? "Ora è spento: scegli un colore per accenderlo." : TargetList.First(t => t.Target == _target).Hint;
        Picker.Color = ColorOf(_target);
        TaskbarBox.IsEnabled = !_look.SystemLight;
        TaskbarBox.IsChecked = _look.AccentOnTaskbar && !_look.SystemLight;
        // sotto il colore solo ciò che riguarda il componente scelto
        static Visibility Show(bool on) => on ? Visibility.Visible : Visibility.Collapsed;
        bool all = _target == Target.All;
        TaskbarBox.Visibility = Show(all || _target == Target.Taskbar);
        TaskbarHint.Visibility = Show(all && _look.SystemLight);
        TitlesBox.Visibility = Show(all || _target == Target.Titles);
        IconsBox.Visibility = Show(all || _target == Target.Icons);
        IconsHint.Visibility = Show(_target == Target.Icons);
        TitlesBox.IsChecked = _look.AccentOnTitles;
        TransparencyBox.IsChecked = _look.Transparency;
        AnimationsBox.IsChecked = _look.Animations;

        IconsBox.IsChecked = _icons.Enabled;
        IconsPanel.Visibility = Show(_icons.Enabled && _target == Target.Icons);
        (_icons.Style == IconTintStyle.Solid ? StyleSolid : StyleShade).IsChecked = true;
        AmountSlider.Value = _icons.Amount;
        FoldersBox.IsChecked = _icons.Folders;
        DesktopFoldersBox.IsChecked = _icons.DesktopFolders;
        SystemBox.IsChecked = _icons.System;
        DesktopBox.IsChecked = _icons.Desktop;
        PinsBox.IsChecked = _icons.Taskbar;
        RunningBox.IsChecked = _icons.Running;
        StartMenuBox.IsChecked = _icons.StartMenu;
        DocumentsBox.IsChecked = _icons.Documents;
        _syncing = false;

        // sempre premibile: un pulsante spento senza spiegazione sembra un guasto
        ApplyButton.IsEnabled = !_busy;
        if (!_busy) StatusText.Text = _look != _current || IconsChanged ? "Modifiche non ancora applicate." : NothingToApply;
        RestoreButton.IsEnabled = Options.IsEnabled = Combos.IsEnabled = !_busy;
        RestoreButton.Visibility = S.WindowsLookBackup is not null || WindowsIcons.HasBackup ? Visibility.Visible : Visibility.Collapsed;
        RefreshButton.Visibility = S.IconTintColor is null ? Visibility.Collapsed : Visibility.Visible;
        RefreshButton.IsEnabled = !_busy;
        ShowPreview();
    }

    private string NothingToApply => _icons.Enabled
        ? "Windows ha già questo aspetto. «Applica» ripassa le icone, comprese quelle nuove."
        : "Windows ha già questo aspetto. Il filtro icone è spento.";

    /// <summary>Firma del filtro applicato: cambia anche se segue il colore di Windows e questo cambia.</summary>
    private string IconSignature => _icons.Enabled ? $"{IconColor.ToHex()}|{_icons with { Color = null }}" : "";
    private bool IconsChanged => IconSignature != (S.IconTintApplied ?? "");

    private void Mode_Checked(object sender, RoutedEventArgs e)
    {
        if (_syncing) return;
        _look = _look with { SystemLight = sender == ModeLight, AppsLight = sender != ModeDark };
        Changed();
    }

    private void Look_Click(object sender, RoutedEventArgs e)
    {
        _look = _look with
        {
            AccentOnTaskbar = _look.SystemLight ? _look.AccentOnTaskbar : TaskbarBox.IsChecked == true,
            AccentOnTitles = TitlesBox.IsChecked == true, Transparency = TransparencyBox.IsChecked == true, Animations = AnimationsBox.IsChecked == true,
        };
        Changed();
    }

    private void Icons_Checked(object sender, RoutedEventArgs e) { if (!_syncing) Icons_Click(sender, e); }

    private void Icons_Click(object sender, RoutedEventArgs e)
    {
        _icons = _icons with
        {
            Enabled = IconsBox.IsChecked == true,
            Style = StyleSolid.IsChecked == true ? IconTintStyle.Solid : IconTintStyle.Shade,
            Folders = FoldersBox.IsChecked == true, DesktopFolders = DesktopFoldersBox.IsChecked == true, System = SystemBox.IsChecked == true, Desktop = DesktopBox.IsChecked == true,
            Taskbar = PinsBox.IsChecked == true, Documents = DocumentsBox.IsChecked == true,
            Running = RunningBox.IsChecked == true, StartMenu = StartMenuBox.IsChecked == true,
        };
        Changed();
    }

    private void Amount_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_syncing || !IsInitialized) return;
        _icons = _icons with { Amount = Math.Round(AmountSlider.Value, 2) };
        Changed();
    }

    // ---------- Anteprima ----------

    private void Compare_Down(object sender, MouseButtonEventArgs e) { _comparing = true; ShowPreview(); }

    private void Compare_Up(object sender, MouseEventArgs e)
    {
        if (!_comparing) return;
        _comparing = false;
        ShowPreview();
    }

    private void ShowPreview()
    {
        var look = _comparing ? _current : _look;
        var shades = WindowsTheme.Shades(look.AccentRgb);
        Rgb Hex(string h) => Parse(h);
        static bool Bright(Rgb c) => 0.299 * c.R + 0.587 * c.G + 0.114 * c.B > 150;
        var (black, white) = (Hex("#1A1A1A"), Rgb.White);

        // finestra: Windows usa una tonalità chiara del colore in scuro, una scura in chiaro
        bool light = look.AppsLight;
        var text = Brush(light ? black : white);
        var control = light ? shades[4] : shades[1];
        MockWindow.Background = Brush(Hex(light ? "#F3F3F3" : "#202020"));
        MockWindow.BorderBrush = Brush(look.AccentOnTitles ? look.TitleRgb : Hex(light ? "#C8C8C8" : "#454545"));
        MockTitle.Background = look.AccentOnTitles ? Brush(look.TitleRgb) : Brushes.Transparent;
        MockTitleText.Foreground = MockTitleButtons.Foreground = look.AccentOnTitles ? Brush(Bright(look.TitleRgb) ? black : white) : text;
        MockText1.Foreground = MockText2.Foreground = MockText3.Foreground = MockText4.Foreground = text;
        MockSelected.Background = Brush(light ? black : white, 0.07);
        MockCard.Background = Brush(Hex(light ? "#FFFFFF" : "#2D2D2D"));
        MockMarker.Background = MockButton.Background = Brush(control);
        MockToggle.Background = look.Transparency ? Brush(control) : Brush(Hex("#8A8A8A"), 0.5);
        MockKnob.HorizontalAlignment = look.Transparency ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        MockKnob.Margin = look.Transparency ? new Thickness(0, 0, 4, 0) : new Thickness(4, 0, 0, 0);
        MockKnob.Fill = MockButtonText.Foreground = Brush(Bright(control) ? black : white);
        MockLink.Foreground = Brush(light ? shades[5] : shades[0]);

        bool colored = look.AccentOnTaskbar && !look.SystemLight;
        var bar = colored ? look.TaskbarRgb : Hex(look.SystemLight ? "#EEEEEE" : "#1C1C1C");
        MockTaskbar.Background = Brush(bar, look.Transparency ? 0.86 : 1);
        MockClock.Foreground = Brush(look.SystemLight ? black : white);

        // con «com'è ora» il filtro mostrato è quello applicato davvero
        bool tint = _comparing ? false : _icons.Enabled;
        ImageSource Icon(IconImage icon, bool inScope) =>
            (tint && inScope ? icon.Tint(IconColor, _icons.Style, _icons.Amount) : icon).ToBitmap();
        MockIcons.Children.Clear();
        MockFolders.Children.Clear();
        MockPins.Children.Clear();
        // pulsante Start: quattro quadrati
        var start = new System.Windows.Controls.Primitives.UniformGrid { Rows = 2, Columns = 2, Width = 22, Height = 22, Margin = new Thickness(6, 0, 8, 0) };
        for (int i = 0; i < 4; i++)
            start.Children.Add(new Border { Margin = new Thickness(1), CornerRadius = new CornerRadius(1), Background = Brush(look.SystemLight ? shades[4] : shades[1]) });
        MockPins.Children.Add(start);
        for (int i = 0; i < _samples.Count; i++)
        {
            var (name, icon, taskbar) = _samples[i];
            if (taskbar)
            {
                MockPins.Children.Add(new Image { Source = Icon(icon, _icons.Taskbar), Width = 24, Height = 24, Margin = new Thickness(8, 0, 8, 0) });
                continue;
            }
            var image = Icon(icon, i == 0 ? _icons.DesktopFolders : i < 3 ? _icons.System : _icons.Desktop);
            var label = new TextBlock
            {
                Text = name, FontSize = 11, Foreground = Brushes.White, MaxWidth = 78, TextTrimming = TextTrimming.CharacterEllipsis,
                HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 0),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { ShadowDepth = 1, BlurRadius = 3, Opacity = 0.9 }
            };
            MockIcons.Children.Add(new StackPanel
            {
                Width = 82, Margin = new Thickness(0, 0, 0, 12), Children = { new Image { Source = image, Width = 44, Height = 44 }, label }
            });
            if (i == 0)
                for (int n = 0; n < 4; n++) MockFolders.Children.Add(new Image { Source = Icon(icon, _icons.Folders), Width = 52, Height = 52, Margin = new Thickness(0, 0, 14, 0) });
        }
    }

    // ---------- Conferma ----------

    private async void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var (look, icons, color, signature) = (_look, _icons, IconColor, IconSignature);
        // senza modifiche si ripassano le icone: servono per i collegamenti aggiunti dopo
        bool iconsChanged = IconsChanged || (look == _current && icons.Enabled);
        if (look == _current && !iconsChanged) { StatusText.Text = NothingToApply; return; }
        _busy = true;
        StatusText.Text = iconsChanged && icons.Enabled ? "Applicazione in corso, le icone richiedono qualche secondo…" : "Applicazione in corso…";
        Changed();
        string status = "Aspetto di Windows aggiornato.";
        try
        {
            if (look != _current)
            {
                S.WindowsLookBackup ??= WindowsTheme.Backup(); // il primo resta: è l'aspetto da ripristinare
                S.Save();
                await Task.Run(() => WindowsTheme.Apply(look));
                S.WindowsTaskbarColor = look.TaskbarColor;
            }
            if (iconsChanged)
            {
                if (icons.Enabled)
                {
                    var r = await WindowsIcons.ApplyAsync(icons, color);
                    status = $"Fatto: {r.Changed} icone cambiate" + (r.Failed > 0 ? $", {r.Failed} non modificabili." : ".")
                        + (r.AdminDenied ? " Le altre cartelle e i programmi comuni a tutti gli utenti sono rimasti com'erano: manca l'autorizzazione." : "");
                    S.IconTintApplied = r.AdminDenied ? "" : signature; // così «Applica» permette di riprovare
                }
                else if (await WindowsIcons.RestoreAsync()) S.IconTintApplied = "";
                else status = "Le icone delle cartelle non sono state ripristinate: manca l'autorizzazione.";
            }
            S.IconTint = icons;
            if (iconsChanged)
            {
                S.IconTintColor = icons.Enabled ? color.ToHex() : null;
                _app.UpdateWindowIcons();
            }
            _app.NotifySettingsChanged();
        }
        catch (Exception ex)
        {
            Log.Write("Windows: applicazione non riuscita: " + ex);
            status = "Non riuscito: " + ex.Message.Trim();
        }
        Finish(status);
    }

    private async void Restore_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        _busy = true;
        StatusText.Text = "Ripristino in corso…";
        Changed();
        string status = "Aspetto e icone di Windows ripristinati.";
        try
        {
            if (S.WindowsLookBackup is { } backup)
            {
                await Task.Run(() => WindowsTheme.Restore(backup));
                S.WindowsLookBackup = null;
                S.WindowsTaskbarColor = null;
            }
            if (WindowsIcons.HasBackup)
            {
                if (!await WindowsIcons.RestoreAsync()) status = "Ripristinato tutto tranne le cartelle: manca l'autorizzazione.";
            }
            S.IconTintApplied = "";
            S.IconTintColor = null;
            _icons = S.IconTint = _icons with { Enabled = false };
            _app.UpdateWindowIcons();
            _look = WindowsTheme.Read();
            _app.NotifySettingsChanged();
        }
        catch (Exception ex)
        {
            Log.Write("Windows: ripristino non riuscito: " + ex);
            status = "Ripristino non riuscito: " + ex.Message.Trim();
        }
        Finish(status);
    }

    private void Finish(string status)
    {
        _busy = false;
        S.Save(); // subito: contiene l'aspetto da ripristinare e lo stato del filtro
        _current = WindowsTheme.Read(S.WindowsTaskbarColor);
        // Windows ignora il colore sulla barra in modalità chiara: non è una modifica in sospeso
        if (_look.SystemLight) _look = _look with { AccentOnTaskbar = _current.AccentOnTaskbar };
        Changed();
        StatusText.Text = status;
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        RefreshButton.IsEnabled = false;
        try
        {
            await WindowsIcons.RefreshAsync();
            StatusText.Text = "Icone aggiornate. Quelle delle cartelle possono impiegare qualche secondo.";
        }
        catch (Exception ex)
        {
            Log.Write("Windows: aggiornamento icone: " + ex);
            StatusText.Text = "Aggiornamento non riuscito: " + ex.Message.Trim();
        }
        RefreshButton.IsEnabled = true;
    }
}
