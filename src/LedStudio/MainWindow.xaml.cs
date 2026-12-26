using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Navigation;
using System.Windows.Shapes;
using System.Windows.Threading;
using LedStudio.Core;

namespace LedStudio;

public partial class MainWindow : Window
{
    private const int PreviewCount = 30;
    private const int LiveStops = 12;

    private readonly App _app = App.Current;
    private readonly Ellipse[] _previewLeds = new Ellipse[PreviewCount];
    private readonly Rgb[] _previewBuf = new Rgb[PreviewCount];
    private readonly DispatcherTimer _previewTimer;
    private readonly LinearGradientBrush _liveBrush = new() { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
    private readonly SolidColorBrush _logoGlowBrush = new(Colors.Transparent);
    private readonly System.Collections.Generic.List<RadioButton> _effectButtons = new();
    private bool _syncing;
    private bool _hardwareScanned;
    private string _deviceSignature = "";

    private static readonly string[] ColorPresets =
    {
        "#FF0000", "#FF5A00", "#FFB400", "#FFFF00", "#7CFF00", "#00FF40", "#00FFC8",
        "#00C8FF", "#0060FF", "#3C00FF", "#9000FF", "#FF00D0", "#FF0070", "#FFFFFF",
    };

    /// <summary>Se false, chiudere la finestra la nasconde soltanto (l'app resta nella tray).</summary>
    public bool AllowClose { get; set; }

    private AppSettings S => _app.Settings;

    public MainWindow()
    {
        InitializeComponent();

        for (int i = 0; i < PreviewCount; i++)
        {
            var e = new Ellipse
            {
                Width = 16, Height = 16, Fill = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Center,
                Effect = new DropShadowEffect { ShadowDepth = 0, BlurRadius = 18, Opacity = 1 }
            };
            _previewLeds[i] = e;
            PreviewLeds.Items.Add(e);
        }
        for (int i = 0; i < LiveStops; i++) _liveBrush.GradientStops.Add(new GradientStop(Colors.Black, (double)i / (LiveStops - 1)));
        LogoGlow.Fill = _logoGlowBrush;

        foreach (var hex in ColorPresets)
        {
            Rgb.TryParseHex(hex, out var c);
            var b = new Button
            {
                Width = 28, Height = 28, Padding = new Thickness(0), Margin = new Thickness(0, 0, 7, 7), BorderThickness = new Thickness(0),
                Background = new SolidColorBrush(ToColor(c)), ToolTip = hex, Tag = hex
            };
            b.Click += Preset_Click;
            PresetPanel.Children.Add(b);
        }

        BuildEffectButtons();
        RebuildThemeList();

        var ver = Assembly.GetExecutingAssembly().GetName().Version;
        VersionText.Text = $"LED Studio Lite {ver?.ToString(3)} · impostazioni in {AppSettings.Folder}";

        _previewTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        _previewTimer.Tick += (_, _) => RenderPreview();

        _app.SettingsChanged += SyncFromSettings;
        _app.Devices.DevicesChanged += () => Dispatcher.BeginInvoke(() => { RebuildDeviceList(); RebuildIdleDevices(); });
        Themes.Changed += OnThemeChanged;
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) { SyncFromSettings(); RebuildDeviceList(); _previewTimer.Start(); }
            else _previewTimer.Stop();
        };
        SizeChanged += (_, _) =>
        {
            // finestra stretta: le schede hanno la precedenza, stato e accensione restano come icone
            StatusText.Visibility = ActualWidth < 1340 ? Visibility.Collapsed : Visibility.Visible;
            LogoText.Visibility = ActualWidth < 1180 ? Visibility.Collapsed : Visibility.Visible;
            PowerText.Visibility = ActualWidth < 1080 ? Visibility.Collapsed : Visibility.Visible;
        };
        StateChanged += (_, _) =>
        {
            // con WindowChrome la finestra massimizzata sborda di qualche pixel oltre lo schermo
            Root.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
            MaxButton.Content = WindowState == WindowState.Maximized ? "" : "";
            if (WindowState == WindowState.Minimized) _previewTimer.Stop();
            else if (IsVisible) _previewTimer.Start();
        };

        SyncFromSettings();
        RebuildDeviceList();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!AllowClose)
        {
            e.Cancel = true;
            Hide();
            PageWallpaper.ReleaseMemory();
            _app.OnWindowHidden();
            return;
        }
        _app.SettingsChanged -= SyncFromSettings;
        Themes.Changed -= OnThemeChanged;
        base.OnClosing(e);
    }

    /// <summary>Collega una proprietà a una risorsa del tema, così segue i cambi di tema.</summary>
    private static T Res<T>(T element, DependencyProperty property, string key) where T : FrameworkElement
    {
        element.SetResourceReference(property, key);
        return element;
    }

    // ---------- Barra del titolo ----------

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    // ---------- Sincronizzazione UI <-> impostazioni ----------

    private void SyncFromSettings()
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(SyncFromSettings); return; }
        _syncing = true;
        try
        {
            var info = Effects.Info(S.Effect);
            foreach (var rb in _effectButtons)
                rb.IsChecked = (string)rb.Tag == S.Effect.ToString();
            var active = S.Presets.FirstOrDefault(p => p.Matches(S));
            HeroEffect.Text = info.Label.ToUpperInvariant();
            HeroGroup.Text = Effects.GroupLabel(info.Group).ToUpperInvariant() + (info.IsMusic ? "  ♪" : "");
            HeroSub.Text = active is null ? info.Description : $"Preset «{active.Name}» · {info.Description}";
            SpeedLabel.Text = info.IsMusic ? "Sensibilità" : "Velocità";
            AudioPanel.Visibility = info.IsMusic ? Visibility.Visible : Visibility.Collapsed;
            RebuildPresetList();
            SpeedSlider.Value = S.Speed;
            BrightSlider.Value = S.Brightness;
            SpeedText.Text = $"{S.Speed * 100:0}%";
            BrightText.Text = $"{S.Brightness * 100:0}%";
            Swatch1.Background = new SolidColorBrush(ToColor(S.Primary));
            Swatch2.Background = new SolidColorBrush(ToColor(S.Secondary));
            var (h, sat, _) = EditedColor.ToHsv();
            if (sat > 0.001) HueSlider.Value = h;
            SatSlider.Value = sat;
            if (!HexBox.IsKeyboardFocusWithin) HexBox.Text = EditedColor.ToHex();
            ColorSection.Opacity = info.UsesColor1 || info.UsesColor2 ? 1 : 0.4;
            EditColor2.Visibility = info.UsesColor2 ? Visibility.Visible : Visibility.Collapsed;
            if (!info.UsesColor2 && EditColor2.IsChecked == true) EditColor1.IsChecked = true;
            PowerText.Text = S.Effect == EffectKind.Off ? "Accendi LED" : "Spegni LED";

            AutoStartBox.IsChecked = AutoStart.IsEnabled;
            LaunchOpenRgbBox.IsChecked = S.LaunchOpenRgb;
            UseAsusAuraBox.IsChecked = S.UseAsusAura;
            if (!OpenRgbPathBox.IsKeyboardFocusWithin) OpenRgbPathBox.Text = S.OpenRgbPath ?? _app.Devices.OpenRgb.FindOpenRgb() ?? "";
            if (!HostBox.IsKeyboardFocusWithin) HostBox.Text = S.OpenRgbHost;
            if (!PortBox.IsKeyboardFocusWithin) PortBox.Text = S.OpenRgbPort.ToString();
            SyncIdle();
        }
        finally { _syncing = false; }
    }

    // ---------- Quando LED Studio Lite non è attivo ----------

    private static readonly string[] IdlePalette =
        { "#00A0FF", "#00FFD0", "#00FF40", "#FFFFFF", "#FFB000", "#FF3000", "#FF0060", "#A040FF" };

    private void SyncIdle()
    {
        IdleEnabledBox.IsChecked = S.IdleEnabled;
        IdlePanel.IsEnabled = S.IdleEnabled;
        IdlePanel.Opacity = S.IdleEnabled ? 1 : 0.45;

        if (IdleEffectList.Children.Count == 0)
        {
            foreach (var (fx, label) in IdleLighting.Choices)
            {
                var rb = new RadioButton { GroupName = "idle", Content = label, Tag = fx };
                rb.SetResourceReference(StyleProperty, "Pill");
                rb.Checked += (_, _) => { if (!_syncing) { S.IdleEffect = fx; _app.NotifySettingsChanged(); } };
                IdleEffectList.Children.Add(rb);
            }
        }
        foreach (RadioButton rb in IdleEffectList.Children) rb.IsChecked = (IdleEffect)rb.Tag == S.IdleEffect;

        bool usesColor = S.IdleEffect is IdleEffect.Static or IdleEffect.Breathing;
        IdleColorRow.Opacity = usesColor ? 1 : 0.4;
        IdleColorRow.IsEnabled = usesColor;
        string current = S.IdleRgb.ToHex();
        IdleSwatches.Children.Clear();
        foreach (var hex in IdlePalette)
        {
            Rgb.TryParseHex(hex, out var c);
            bool selected = string.Equals(c.ToHex(), current, StringComparison.OrdinalIgnoreCase);
            var dot = new Border
            {
                Width = 22, Height = 22, CornerRadius = new CornerRadius(11),
                Background = new SolidColorBrush(ToColor(c)),
                BorderThickness = new Thickness(selected ? 2.5 : 1),
                BorderBrush = selected ? Brushes.White : new SolidColorBrush(Color.FromArgb(0x60, 0xFF, 0xFF, 0xFF)),
            };
            var b = new Button { Content = dot, Margin = new Thickness(0, 0, 8, 0), ToolTip = c.ToHex(), Cursor = Cursors.Hand };
            b.SetResourceReference(StyleProperty, "BareButton");
            System.Windows.Automation.AutomationProperties.SetName(b, "Colore " + c.ToHex());
            b.Click += (_, _) => { S.IdleColor = c.ToHex(); _app.NotifySettingsChanged(); };
            IdleSwatches.Children.Add(b);
        }
        if (!IdleHexBox.IsKeyboardFocusWithin) IdleHexBox.Text = current;
        RebuildIdleDevices();
    }

    /// <summary>Per ogni dispositivo: quale modalità hardware verrà usata e se resta anche a PC spento.</summary>
    private void RebuildIdleDevices()
    {
        IdleDeviceList.Children.Clear();
        var list = _app.Devices.OpenRgb.ApplyIdleAsync(S.IdleEffect, S.IdleRgb, apply: false).GetAwaiter().GetResult();
        if (list.Count == 0)
        {
            IdleDeviceList.Children.Add(new TextBlock { Text = "Nessun dispositivo OpenRGB attivo.", Style = (Style)FindResource("Hint") });
            return;
        }
        foreach (var d in list)
        {
            var (glyph, brush, note) = d.ModeName is null
                ? ("", "MutedBrush", "nessun effetto adatto nel dispositivo: resta l'ultimo colore")
                : d.Persists
                    ? ("", "OkBrush", "salvato nel dispositivo: acceso anche all'accensione del PC")
                    : ("", "WarnBrush", "attivo ad app chiusa; dopo lo spegnimento il dispositivo potrebbe tornare al suo effetto di fabbrica");
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            var ic = Res(new TextBlock { Text = glyph, FontSize = 13, Width = 24, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0) },
                TextBlock.ForegroundProperty, brush);
            ic.SetResourceReference(StyleProperty, "Icon");
            DockPanel.SetDock(ic, Dock.Left);
            row.Children.Add(ic);
            var tb = new TextBlock { TextWrapping = TextWrapping.Wrap };
            tb.Inlines.Add(new System.Windows.Documents.Run(d.DeviceName) { FontWeight = FontWeights.SemiBold });
            var noteRun = new System.Windows.Documents.Run((d.ModeName is null ? "" : $"  ·  modalità «{d.ModeName}»") + "  —  " + note);
            noteRun.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "MutedBrush");
            tb.Inlines.Add(noteRun);
            row.Children.Add(tb);
            IdleDeviceList.Children.Add(row);
        }
    }

    private void IdleEnabled_Click(object sender, RoutedEventArgs e)
    {
        if (_syncing) return;
        S.IdleEnabled = IdleEnabledBox.IsChecked == true;
        _app.NotifySettingsChanged();
    }

    private void IdleHex_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) IdleHex_Commit(sender, e);
    }

    private void IdleHex_Commit(object sender, RoutedEventArgs e)
    {
        if (Rgb.TryParseHex(IdleHexBox.Text, out var c)) { S.IdleColor = c.ToHex(); _app.NotifySettingsChanged(); }
        else IdleHexBox.Text = S.IdleRgb.ToHex();
    }

    private async void IdleTest_Click(object sender, RoutedEventArgs e)
    {
        IdleTestButton.IsEnabled = false;
        IdleTestText.Text = "Effetto «a riposo» sui dispositivi…";
        try
        {
            var r = await _app.TestIdleDefaultAsync(5);
            IdleTestText.Text = r.Any(d => d.ModeName is not null) ? "Prova terminata, effetti ripresi." : "Nessun dispositivo supporta l'effetto scelto.";
        }
        catch (Exception ex) { IdleTestText.Text = "Errore: " + ex.Message; }
        finally { IdleTestButton.IsEnabled = true; }
    }

    private bool EditingSecond => EditColor2.IsChecked == true;

    private Rgb EditedColor => EditingSecond ? S.Secondary : S.Primary;

    private void SetEditedColor(Rgb c)
    {
        if (EditingSecond) S.Color2 = c.ToHex(); else S.Color1 = c.ToHex();
        // scegliere un colore con un effetto che non lo usa passa a "Statico"
        var fx = Effects.Info(S.Effect);
        if (!fx.UsesColor1 && !fx.UsesColor2) S.Effect = EffectKind.Static;
        _app.NotifySettingsChanged();
    }

    // ---------- Temi ----------

    private void OnThemeChanged()
    {
        _deviceSignature = "";
        RebuildDeviceList();
        RebuildPresetList();
        RebuildThemeList();
    }

    private void RebuildThemeList()
    {
        ThemeList.Children.Clear();
        foreach (var t in Themes.All)
        {
            var theme = t;
            bool selected = Themes.Current.Id == t.Id;
            // mini anteprima: sfondo, due "pannelli" e la barra d'accento
            var preview = new Grid { Height = 64, ClipToBounds = true };
            preview.Children.Add(new Border { Background = new SolidColorBrush(Themes.C(t.Bg)), CornerRadius = new CornerRadius(8) });
            preview.Children.Add(new Border
            {
                Background = new LinearGradientBrush(Themes.C(t.PanelTop), Themes.C(t.PanelBottom), 90),
                BorderBrush = new SolidColorBrush(Themes.C(t.Border)), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6), Margin = new Thickness(8, 14, 70, 8)
            });
            preview.Children.Add(new Border
            {
                Background = Themes.Gradient(t, new Point(0, 0), new Point(1, 0)), CornerRadius = new CornerRadius(8),
                Width = 50, Height = 16, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 10, 10)
            });
            preview.Children.Add(new Border
            {
                Background = Themes.Gradient(t, new Point(0, 0), new Point(1, 0)), Height = 3, VerticalAlignment = VerticalAlignment.Top,
                CornerRadius = new CornerRadius(8, 8, 0, 0)
            });

            var title = new TextBlock { Text = t.Name, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 0) };
            title.SetResourceReference(TextBlock.FontFamilyProperty, "HeadFont");
            var desc = Res(new TextBlock { Text = t.Description, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) },
                TextBlock.ForegroundProperty, "MutedBrush");

            var tile = new Border
            {
                Width = 196, Margin = new Thickness(0, 0, 12, 12), Padding = new Thickness(10), CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(selected ? 2 : 1),
                Child = new StackPanel { Children = { preview, title, desc } }, ToolTip = $"Tema {t.Name}"
            };
            tile.SetResourceReference(Border.BackgroundProperty, "Panel2Brush");
            tile.SetResourceReference(Border.BorderBrushProperty, selected ? "AccentBrush" : "BorderBrush");
            if (selected)
                tile.Effect = new DropShadowEffect { ShadowDepth = 0, BlurRadius = 16, Opacity = 0.6, Color = Themes.C(t.Accent1) };
            var button = new Button { Content = tile, Tag = t.Id };
            button.SetResourceReference(StyleProperty, "BareButton");
            System.Windows.Automation.AutomationProperties.SetName(button, $"Tema {t.Name}");
            button.Click += (_, _) =>
            {
                S.Theme = theme.Id;
                Themes.Apply(theme.Id);
                _app.NotifySettingsChanged();
            };
            ThemeList.Children.Add(button);
        }
    }

    // ---------- Dispositivi ----------

    private void RebuildDeviceList()
    {
        var devices = _app.Devices.Devices;
        UpdateStatusTexts(devices);
        // il controllo periodico (ogni 15 s) non deve cancellare un'uscita che l'utente sta configurando
        var signature = string.Join("|", devices.Select(d => $"{d.Id}:{d.LedCount}:{d.IsAvailable}"));
        if (signature == _deviceSignature && DeviceList.Children.Count > 0) return;
        _deviceSignature = signature;

        DeviceList.Children.Clear();
        foreach (var d in devices)
        {
            var zones = (d as IZoneConfigurable)?.ConfigurableZones ?? Array.Empty<ZoneInfo>();
            bool enabled = !S.IsDisabled(d.Id);
            string ledText = d.LedCount == 0 && zones.Count > 0 ? "LED da configurare" : $"{d.LedCount} LED";

            var icon = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Top };
            icon.SetResourceReference(Border.BackgroundProperty, "AccentSoftBrush");
            var glyph = new TextBlock { Text = Icons.ForKind(d.Kind), FontSize = 17 };
            glyph.SetResourceReference(StyleProperty, "Icon");
            glyph.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
            icon.Child = glyph;

            var toggle = new CheckBox { IsChecked = enabled, Tag = d.Id, ToolTip = enabled ? "Controllato da LED Studio Lite" : "Non controllato", VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8, 8, 0, 0) };
            toggle.Click += (_, _) =>
            {
                S.SetEnabled((string)toggle.Tag, toggle.IsChecked == true);
                _app.NotifySettingsChanged();
            };

            var title = new TextBlock { Text = d.Name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = d.Name };
            var sub = Res(new TextBlock
            {
                Text = $"{d.Kind} · {ledText}" + (d.IsAvailable ? "" : " · non disponibile"),
                FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0)
            }, TextBlock.ForegroundProperty, d.LedCount == 0 ? "WarnBrush" : "MutedBrush");
            var backend = Res(new TextBlock { Text = d.Backend, FontSize = 10.5, Margin = new Thickness(0, 2, 0, 0) },
                TextBlock.ForegroundProperty, "AccentBrush");

            var head = new DockPanel();
            DockPanel.SetDock(icon, Dock.Left);
            DockPanel.SetDock(toggle, Dock.Right);
            head.Children.Add(icon);
            head.Children.Add(toggle);
            head.Children.Add(new StackPanel { Children = { title, sub, backend } });

            var card = new StackPanel { Children = { head } };
            if (zones.Count > 0)
            {
                var editor = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
                foreach (var z in zones) editor.Children.Add(BuildZoneEditor(d.Id, z));
                editor.Children.Add(Res(new TextBlock
                {
                    Text = "Indica cosa è collegato a ogni uscita, poi premi Applica.",
                    FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0)
                }, TextBlock.ForegroundProperty, "MutedBrush"));
                card.Children.Add(new Expander
                {
                    Header = Res(new TextBlock { Text = $"Configura uscite ({zones.Count})", FontSize = 12 }, TextBlock.ForegroundProperty, "AccentBrush"),
                    Content = editor, IsExpanded = false,Margin = new Thickness(50, 8, 0, 0)
                });
            }
            var tile = new Border { Child = card, Opacity = enabled ? 1 : 0.6 };
            tile.SetResourceReference(StyleProperty, "Tile");
            DeviceList.Children.Add(tile);
        }
        NoDevicesPanel.Visibility = devices.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Riga di configurazione di un'uscita: tipo (ventola/striscia/LED), quantità, totale LED, Applica.</summary>
    private FrameworkElement BuildZoneEditor(string deviceId, ZoneInfo z)
    {
        var saved = S.GetZone(deviceId, z.Index);
        var preset = LedPreset.All.FirstOrDefault(p => p.Id == saved?.Preset) ?? LedPreset.All[0];
        int qty = saved is null ? z.Count : (preset.Id == "custom" ? saved.Leds : saved.Quantity);

        var combo = new ComboBox { ItemsSource = LedPreset.All, DisplayMemberPath = nameof(LedPreset.Label), SelectedItem = preset, Margin = new Thickness(0, 4, 0, 4) };
        var qtyLabel = Res(new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }, TextBlock.ForegroundProperty, "MutedBrush");
        var qtyBox = new TextBox { Text = qty.ToString(), Width = 52, Padding = new Thickness(6, 3, 6, 3) };
        var total = Res(new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) }, TextBlock.ForegroundProperty, "MutedBrush");
        var apply = new Button { Content = "Applica", Padding = new Thickness(12, 4, 12, 4), HorizontalAlignment = HorizontalAlignment.Right };

        int Leds()
        {
            var p = (LedPreset)combo.SelectedItem;
            int n = int.TryParse(qtyBox.Text, out var v) ? Math.Max(0, v) : 0;
            return Math.Clamp(n * p.LedsPerUnit, z.Min, z.Max);
        }
        void Update()
        {
            bool custom = ((LedPreset)combo.SelectedItem).Id == "custom";
            qtyLabel.Text = custom ? "LED" : "Quantità";
            total.Text = custom ? $"(max {z.Max})" : $"= {Leds()} LED";
        }
        combo.SelectionChanged += (_, _) => Update();
        qtyBox.TextChanged += (_, _) => Update();
        apply.Click += async (_, _) =>
        {
            var p = (LedPreset)combo.SelectedItem;
            int n = int.TryParse(qtyBox.Text, out var v) ? Math.Max(0, v) : 0;
            _app.Devices.OpenRgb.SetZoneConfig(deviceId, z.Index, new ZoneConfig(Leds(), p.Id, n));
            _app.NotifySettingsChanged();
            apply.IsEnabled = false;
            StatusText.Text = "Applicazione configurazione…";
            try { await Task.Run(_app.Devices.RefreshAsync); }
            finally { apply.IsEnabled = true; }
        };
        Update();

        var row = new DockPanel { Margin = new Thickness(0, 2, 0, 0) };
        DockPanel.SetDock(apply, Dock.Right);
        row.Children.Add(apply);
        row.Children.Add(qtyLabel);
        row.Children.Add(qtyBox);
        row.Children.Add(total);

        return new StackPanel
        {
            Margin = new Thickness(0, 8, 0, 4),
            Children =
            {
                new TextBlock { Text = $"{z.Name} · ora {z.Count} LED", FontSize = 12, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap },
                combo, row
            }
        };
    }

    private void UpdateStatusTexts(System.Collections.Generic.IReadOnlyList<ILightDevice> devices)
    {
        var orgb = _app.Devices.OpenRgb.Status;
        var dl = _app.Devices.DynamicLighting.Status;
        BackendText.Text = $"OpenRGB: {orgb}\nIlluminazione dinamica: {dl}\nASUS Aura: {_app.Devices.Aura.Status}\nTastiere ASUS (HID): {_app.Devices.AsusHid.Status}";
        int leds = devices.Sum(x => x.LedCount);
        StatusText.Text = devices.Count == 0 ? "Nessun dispositivo" : $"{devices.Count} dispositivi · {leds} LED";
        DeviceSummary.Text = devices.Count == 0 ? "Nessun dispositivo controllabile" : $"{devices.Count} collegati · {leds} LED in totale";
        StatusDot.SetResourceReference(Shape.FillProperty, devices.Count == 0 ? "WarnBrush" : "OkBrush");
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button b) b.IsEnabled = false;
        StatusText.Text = "Ricerca dispositivi…";
        try { await Task.Run(_app.Devices.RefreshAsync); }
        finally { if (sender is Button bb) bb.IsEnabled = true; }
    }

    // ---------- Effetti e colori ----------

    private void BuildEffectButtons()
    {
        foreach (var group in Effects.All.GroupBy(e => e.Group))
        {
            string glyph = group.Key switch { EffectGroup.Base => "", EffectGroup.Animated => "", EffectGroup.Vu => "\uE9E9", _ => "" };
            var label = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 4, 0, 8) };
            var ic = Res(new TextBlock { Text = glyph, FontSize = 12, Margin = new Thickness(0, 0, 7, 0) }, TextBlock.ForegroundProperty, "AccentBrush");
            ic.SetResourceReference(StyleProperty, "Icon");
            var tx = Res(new TextBlock { Text = Effects.GroupLabel(group.Key).ToUpperInvariant(), FontSize = 11, FontWeight = FontWeights.SemiBold },
                TextBlock.ForegroundProperty, "MutedBrush");
            tx.SetResourceReference(TextBlock.FontFamilyProperty, "HeadFont");
            label.Children.Add(ic);
            label.Children.Add(tx);
            EffectGroups.Children.Add(label);

            var wrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            foreach (var fx in group)
            {
                var rb = new RadioButton { GroupName = "fx", Content = fx.Label, Tag = fx.Kind.ToString(), ToolTip = fx.Description };
                rb.SetResourceReference(StyleProperty, "Pill");
                rb.Checked += Effect_Checked;
                _effectButtons.Add(rb);
                wrap.Children.Add(rb);
            }
            EffectGroups.Children.Add(wrap);
        }
    }

    private void Effect_Checked(object sender, RoutedEventArgs e)
    {
        if (_syncing || sender is not RadioButton rb) return;
        _app.SetEffect(Enum.Parse<EffectKind>((string)rb.Tag));
    }

    private void PowerButton_Click(object sender, RoutedEventArgs e) => _app.ToggleLights();

    private void EditColor_Checked(object sender, RoutedEventArgs e)
    {
        if (_syncing || !IsLoaded) return;
        SyncFromSettings();
    }

    private void Preset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string hex } && Rgb.TryParseHex(hex, out var c)) SetEditedColor(c);
    }

    private void Hsv_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_syncing || !IsLoaded) return;
        SetEditedColor(Rgb.FromHsv(HueSlider.Value, SatSlider.Value, 1));
    }

    private void HexBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) HexBox_Commit(sender, e);
    }

    private void HexBox_Commit(object sender, RoutedEventArgs e)
    {
        if (Rgb.TryParseHex(HexBox.Text, out var c)) SetEditedColor(c);
        else HexBox.Text = EditedColor.ToHex();
    }

    private void Adjust_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_syncing || !IsLoaded) return;
        S.Speed = SpeedSlider.Value;
        S.Brightness = BrightSlider.Value;
        _app.NotifySettingsChanged();
    }

    /// <summary>Anteprima, striscia RGB sotto la barra del titolo e bagliore del logo, a ~30 fps.</summary>
    private void RenderPreview()
    {
        double t = _app.Engine.Time;
        var audioAn = _app.Engine.Audio;
        var audio = audioAn.IsRunning ? audioAn.Current : AudioFrame.Silent;
        Effects.Render(S, t, _previewBuf, audio);
        for (int i = 0; i < PreviewCount; i++)
        {
            var c = ToColor(_previewBuf[i]);
            if (_previewLeds[i].Fill is SolidColorBrush sb && sb.Color == c) continue;
            _previewLeds[i].Fill = new SolidColorBrush(c);
            ((DropShadowEffect)_previewLeds[i].Effect).Color = c;
        }

        // striscia live: campiona l'anteprima; se i LED sono spenti torna al gradiente del tema
        int r = 0, g = 0, b = 0, max = 0;
        for (int i = 0; i < LiveStops; i++)
        {
            var c = _previewBuf[i * (PreviewCount - 1) / (LiveStops - 1)];
            _liveBrush.GradientStops[i].Color = Color.FromRgb(c.R, c.G, c.B);
            r += c.R; g += c.G; b += c.B;
            max = Math.Max(max, Math.Max(c.R, Math.Max(c.G, c.B)));
        }
        if (max < 20)
        {
            LiveStrip.SetResourceReference(Border.BackgroundProperty, "AccentGradient");
            LiveStrip.Opacity = 0.35;
            _logoGlowBrush.Color = Themes.C(Themes.Current.Accent1);
        }
        else
        {
            if (!ReferenceEquals(LiveStrip.Background, _liveBrush)) LiveStrip.Background = _liveBrush;
            LiveStrip.Opacity = 1;
            var avg = Color.FromRgb((byte)(r / LiveStops), (byte)(g / LiveStops), (byte)(b / LiveStops));
            // porta il colore medio a piena intensità per un bagliore deciso
            double k = 255.0 / Math.Max(1, (int)Math.Max(avg.R, Math.Max(avg.G, avg.B)));
            var glow = Color.FromRgb((byte)Math.Min(255, avg.R * k), (byte)Math.Min(255, avg.G * k), (byte)Math.Min(255, avg.B * k));
            LiveStripGlow.Color = glow;
            _logoGlowBrush.Color = glow;
        }

        if (AudioPanel.Visibility == Visibility.Visible)
        {
            double full = Math.Max(0, ((FrameworkElement)AudioLevelBar.Parent).ActualWidth);
            AudioLevelBar.Width = full * Math.Clamp(audio.Level, 0, 1);
            BeatDot.Opacity = 0.15 + 0.85 * audio.BeatEnvelope(t);
            AudioStatus.Text = audioAn.IsRunning
                ? $"{audioAn.Status} · usa l'audio in riproduzione sul PC, senza microfono"
                : audioAn.Status == "Non attiva" ? "Avvio della cattura audio…" : audioAn.Status;
        }
    }

    // ---------- Preset ----------

    private void RebuildPresetList()
    {
        PresetList.Children.Clear();
        foreach (var p in S.Presets)
        {
            var preset = p;
            bool active = p.Matches(S);
            string fg = active ? "OnAccentBrush" : "TextBrush";
            var apply = Res(new Button
            {
                Content = p.Name, Padding = new Thickness(14, 6, 6, 6), BorderThickness = new Thickness(0),
                Background = Brushes.Transparent, ToolTip = $"{Effects.Info(p.Effect).Label} · clic per applicare",
                FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal
            }, ForegroundProperty, fg);
            apply.Click += (_, _) => _app.ApplyPreset(preset);
            var delete = Res(new Button
            {
                Content = "", FontSize = 9, Padding = new Thickness(6, 4, 10, 4), BorderThickness = new Thickness(0),
                Background = Brushes.Transparent, ToolTip = "Elimina preset", Opacity = 0.7
            }, ForegroundProperty, fg);
            delete.SetResourceReference(FontFamilyProperty, "IconFont");
            delete.Click += (_, _) =>
            {
                if (MessageBox.Show(this, $"Eliminare il preset «{preset.Name}»?", "LED Studio Lite",
                        MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                    _app.DeletePreset(preset);
            };
            var chip = new Border
            {
                CornerRadius = new CornerRadius(18), Margin = new Thickness(0, 0, 8, 8), BorderThickness = new Thickness(1),
                Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { apply, delete } }
            };
            chip.SetResourceReference(Border.BorderBrushProperty, active ? "AccentBrush" : "BorderBrush");
            chip.SetResourceReference(Border.BackgroundProperty, active ? "AccentGradient" : "Panel2Brush");
            if (active) chip.Effect = new DropShadowEffect { ShadowDepth = 0, BlurRadius = 14, Opacity = 0.55, Color = Themes.C(Themes.Current.Accent1) };
            PresetList.Children.Add(chip);
        }
    }

    private void SavePreset_Click(object sender, RoutedEventArgs e)
    {
        var name = PresetNameBox.Text.Trim();
        if (name.Length == 0)
        {
            PresetNameBox.Focus();
            PresetNameBox.ToolTip = "Scrivi un nome per il preset";
            return;
        }
        bool exists = S.Presets.Exists(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        if (exists && MessageBox.Show(this, $"Il preset «{name}» esiste già. Sovrascriverlo con le impostazioni attuali?",
                "LED Studio Lite", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        _app.SavePreset(name);
        PresetNameBox.Text = "";
    }

    private void PresetNameBox_TextChanged(object sender, TextChangedEventArgs e) =>
        PresetNameHint.Visibility = PresetNameBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void PresetNameBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) SavePreset_Click(sender, e);
    }

    // ---------- Navigazione e pagine ----------

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (PageLighting is null) return; // durante InitializeComponent
        PageLighting.Visibility = NavLighting.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageWallpaper.Visibility = NavWallpaper.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageWindows.Visibility = NavWindows.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageHardware.Visibility = NavHardware.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageSettings.Visibility = NavSettings.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (NavHardware.IsChecked == true && !_hardwareScanned) Scan_Click(ScanButton, e);
        if (NavSettings.IsChecked == true) SyncFromSettings();
    }

    private async void Scan_Click(object sender, RoutedEventArgs e)
    {
        _hardwareScanned = true;
        ScanButton.IsEnabled = false;
        ScanStatus.Text = "Scansione in corso…";
        try
        {
            var list = await Task.Run(HardwareScanner.Scan);
            HardwareList.ItemsSource = list;
            ScanStatus.Text = $"{list.Count} componenti trovati che possono avere illuminazione RGB.";
        }
        catch (Exception ex) { ScanStatus.Text = "Scansione non riuscita: " + ex.Message; }
        finally { ScanButton.IsEnabled = true; }
    }

    private void AutoStartBox_Click(object sender, RoutedEventArgs e)
    {
        try { AutoStart.Set(AutoStartBox.IsChecked == true); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "LED Studio Lite", MessageBoxButton.OK, MessageBoxImage.Warning); }
        AutoStartBox.IsChecked = AutoStart.IsEnabled;
    }

    private void Settings_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncing) return;
        S.LaunchOpenRgb = LaunchOpenRgbBox.IsChecked == true;
        bool auraChanged = S.UseAsusAura != (UseAsusAuraBox.IsChecked == true);
        S.UseAsusAura = UseAsusAuraBox.IsChecked == true;
        if (auraChanged) _ = Task.Run(_app.Devices.RefreshAsync); // attiva o restituisce subito i LED ad Armoury Crate
        var path = OpenRgbPathBox.Text.Trim();
        S.OpenRgbPath = path.Length == 0 ? null : path;
        if (!string.IsNullOrWhiteSpace(HostBox.Text)) S.OpenRgbHost = HostBox.Text.Trim();
        if (int.TryParse(PortBox.Text, out int port) && port is > 0 and < 65536) S.OpenRgbPort = port;
        _app.NotifySettingsChanged();
    }

    private void BrowseOpenRgb_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "OpenRGB|OpenRGB.exe|Programmi (*.exe)|*.exe", Title = "Seleziona OpenRGB.exe" };
        if (dlg.ShowDialog(this) == true)
        {
            OpenRgbPathBox.Text = dlg.FileName;
            Settings_Changed(sender, e);
        }
    }

    private void OpenDynamicLighting_Click(object sender, RoutedEventArgs e) => OpenUrl("ms-settings:personalization-lighting");

    private void Link_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        OpenUrl(e.Uri.AbsoluteUri);
        e.Handled = true;
    }

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    private static Color ToColor(Rgb c) => Color.FromRgb(c.R, c.G, c.B);
}
