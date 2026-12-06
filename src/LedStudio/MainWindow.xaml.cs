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
    private const int PreviewCount = 28;

    private readonly App _app = App.Current;
    private readonly Ellipse[] _previewLeds = new Ellipse[PreviewCount];
    private readonly Rgb[] _previewBuf = new Rgb[PreviewCount];
    private readonly DispatcherTimer _previewTimer;
    private bool _syncing;
    private bool _hardwareScanned;

    private static readonly string[] Presets =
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
            var e = new Ellipse { Width = 14, Height = 14, Fill = Brushes.Black, Effect = new DropShadowEffect { ShadowDepth = 0, BlurRadius = 14, Opacity = 0.9 } };
            _previewLeds[i] = e;
            PreviewLeds.Items.Add(e);
        }
        foreach (var hex in Presets)
        {
            Rgb.TryParseHex(hex, out var c);
            var b = new Button
            {
                Width = 26, Height = 26, Padding = new Thickness(0), Margin = new Thickness(0, 0, 6, 6),
                Background = new SolidColorBrush(ToColor(c)), ToolTip = hex, Tag = hex
            };
            b.Click += Preset_Click;
            PresetPanel.Children.Add(b);
        }

        var ver = Assembly.GetExecutingAssembly().GetName().Version;
        VersionText.Text = $"LED Studio {ver?.ToString(3)} · impostazioni in {AppSettings.Folder}";

        _previewTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        _previewTimer.Tick += (_, _) => RenderPreview();

        _app.SettingsChanged += SyncFromSettings;
        _app.Devices.DevicesChanged += () => Dispatcher.BeginInvoke(RebuildDeviceList);
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) { SyncFromSettings(); RebuildDeviceList(); _previewTimer.Start(); }
            else _previewTimer.Stop();
        };
        StateChanged += (_, _) =>
        {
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
            _app.OnWindowHidden();
            return;
        }
        _app.SettingsChanged -= SyncFromSettings;
        base.OnClosing(e);
    }

    // ---------- Sincronizzazione UI <-> impostazioni ----------

    private void SyncFromSettings()
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(SyncFromSettings); return; }
        _syncing = true;
        try
        {
            foreach (RadioButton rb in EffectPanel.Children)
                rb.IsChecked = (string)rb.Tag == S.Effect.ToString();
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
            bool usesColor = S.Effect is EffectKind.Static or EffectKind.Breathing or EffectKind.Wave;
            ColorSection.Opacity = usesColor ? 1 : 0.45;
            EditColor2.Visibility = S.Effect == EffectKind.Wave ? Visibility.Visible : Visibility.Collapsed;
            if (S.Effect != EffectKind.Wave && EditColor2.IsChecked == true) EditColor1.IsChecked = true;
            PowerButton.Content = S.Effect == EffectKind.Off ? "Accendi LED" : "Spegni LED";

            AutoStartBox.IsChecked = AutoStart.IsEnabled;
            LaunchOpenRgbBox.IsChecked = S.LaunchOpenRgb;
            if (!OpenRgbPathBox.IsKeyboardFocusWithin) OpenRgbPathBox.Text = S.OpenRgbPath ?? _app.Devices.OpenRgb.FindOpenRgb() ?? "";
            if (!HostBox.IsKeyboardFocusWithin) HostBox.Text = S.OpenRgbHost;
            if (!PortBox.IsKeyboardFocusWithin) PortBox.Text = S.OpenRgbPort.ToString();
        }
        finally { _syncing = false; }
    }

    private bool EditingSecond => EditColor2.IsChecked == true;

    private Rgb EditedColor => EditingSecond ? S.Secondary : S.Primary;

    private void SetEditedColor(Rgb c)
    {
        if (EditingSecond) S.Color2 = c.ToHex(); else S.Color1 = c.ToHex();
        // scegliere un colore con un effetto che non lo usa passa a "Statico"
        if (S.Effect is EffectKind.Rainbow or EffectKind.ColorCycle or EffectKind.Off) S.Effect = EffectKind.Static;
        _app.NotifySettingsChanged();
    }

    // ---------- Dispositivi ----------

    private string _deviceSignature = "";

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
            var title = new TextBlock { Text = d.Name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            var zones = (d as IZoneConfigurable)?.ConfigurableZones ?? Array.Empty<ZoneInfo>();
            string ledText = d.LedCount == 0 && zones.Count > 0 ? "LED da configurare" : $"{d.LedCount} LED";
            var sub = new TextBlock
            {
                Text = $"{d.Kind} · {d.Backend} · {ledText}" + (d.IsAvailable ? "" : " · non disponibile"),
                Foreground = (Brush)FindResource(d.LedCount == 0 ? "WarnBrush" : "MutedBrush"), FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap
            };
            var cb = new CheckBox
            {
                IsChecked = !S.IsDisabled(d.Id),
                Content = new StackPanel { Children = { title, sub }, Margin = new Thickness(6, 0, 0, 0) },
                Tag = d.Id, ToolTip = d.Name
            };
            cb.Click += (_, _) =>
            {
                S.SetEnabled((string)cb.Tag, cb.IsChecked == true);
                _app.NotifySettingsChanged();
            };
            var card = new StackPanel { Children = { cb } };
            if (zones.Count > 0)
            {
                var editor = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
                foreach (var z in zones) editor.Children.Add(BuildZoneEditor(d.Id, z));
                editor.Children.Add(new TextBlock
                {
                    Text = "Indica cosa è collegato a ogni uscita, poi premi Applica.",
                    Foreground = (Brush)FindResource("MutedBrush"), FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0)
                });
                card.Children.Add(new Expander
                {
                    Header = new TextBlock { Text = $"Configura uscite ({zones.Count})", FontSize = 12, Foreground = (Brush)FindResource("AccentBrush") },
                    Content = editor, IsExpanded = d.LedCount == 0, Margin = new Thickness(22, 6, 0, 0),
                    Foreground = (Brush)FindResource("TextBrush")
                });
            }
            DeviceList.Children.Add(new Border
            {
                Background = (Brush)FindResource("Panel2Brush"), CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 0, 6), Child = card
            });
        }
        NoDevicesPanel.Visibility = devices.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Riga di configurazione di un'uscita: tipo (ventola/striscia/LED), quantità, totale LED, Applica.</summary>
    private FrameworkElement BuildZoneEditor(string deviceId, ZoneInfo z)
    {
        var saved = S.GetZone(deviceId, z.Index);
        var preset = LedPreset.All.FirstOrDefault(p => p.Id == saved?.Preset) ?? LedPreset.All[0];
        int qty = saved is null ? z.Count : (preset.Id == "custom" ? saved.Leds : saved.Quantity);

        // colore impostato sul TextBlock del modello: lo stile globale (testo chiaro) lo renderebbe invisibile sul fondo chiaro
        var itemText = new FrameworkElementFactory(typeof(TextBlock));
        itemText.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(LedPreset.Label)));
        itemText.SetValue(TextBlock.ForegroundProperty, Brushes.Black);
        var combo = new ComboBox { ItemsSource = LedPreset.All, ItemTemplate = new DataTemplate { VisualTree = itemText }, SelectedItem = preset, Margin = new Thickness(0, 3, 0, 3) };
        var qtyLabel = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Foreground = (Brush)FindResource("MutedBrush"), Margin = new Thickness(0, 0, 6, 0) };
        var qtyBox = new TextBox { Text = qty.ToString(), Width = 48, Padding = new Thickness(4, 2, 4, 2) };
        var total = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), Foreground = (Brush)FindResource("MutedBrush") };
        var apply = new Button { Content = "Applica", Padding = new Thickness(10, 3, 10, 3), HorizontalAlignment = HorizontalAlignment.Right };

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

        var row = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
        DockPanel.SetDock(apply, Dock.Right);
        row.Children.Add(apply);
        row.Children.Add(qtyLabel);
        row.Children.Add(qtyBox);
        row.Children.Add(total);

        return new StackPanel
        {
            Margin = new Thickness(0, 6, 0, 4),
            Children =
            {
                new TextBlock { Text = $"{z.Name} · ora {z.Count} LED", FontSize = 12, FontWeight = FontWeights.SemiBold },
                combo, row
            }
        };
    }

    private void UpdateStatusTexts(System.Collections.Generic.IReadOnlyList<ILightDevice> devices)
    {
        var orgb = _app.Devices.OpenRgb.Status;
        var dl = _app.Devices.DynamicLighting.Status;
        BackendText.Text = $"OpenRGB: {orgb}\nIlluminazione dinamica: {dl}";
        StatusText.Text = devices.Count == 0
            ? "Nessun dispositivo controllabile trovato"
            : $"{devices.Count} dispositivi · {devices.Sum(x => x.LedCount)} LED";
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button b) b.IsEnabled = false;
        StatusText.Text = "Ricerca dispositivi…";
        try { await Task.Run(_app.Devices.RefreshAsync); }
        finally { if (sender is Button bb) bb.IsEnabled = true; }
    }

    // ---------- Effetti e colori ----------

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

    private void RenderPreview()
    {
        EffectEngine.Render(S, _app.Engine.Time, _previewBuf);
        for (int i = 0; i < PreviewCount; i++)
        {
            var c = ToColor(_previewBuf[i]);
            if (_previewLeds[i].Fill is SolidColorBrush sb && sb.Color == c) continue;
            _previewLeds[i].Fill = new SolidColorBrush(c);
            ((DropShadowEffect)_previewLeds[i].Effect).Color = c;
        }
    }

    // ---------- Navigazione e pagine ----------

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (PageLighting is null) return; // durante InitializeComponent
        PageLighting.Visibility = NavLighting.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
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
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "LED Studio", MessageBoxButton.OK, MessageBoxImage.Warning); }
        AutoStartBox.IsChecked = AutoStart.IsEnabled;
    }

    private void Settings_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncing) return;
        S.LaunchOpenRgb = LaunchOpenRgbBox.IsChecked == true;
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
