using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LedStudio.Core;

namespace LedStudio;

/// <summary>
/// Pagina «Sfondo»: migliora un'immagine e la imposta come sfondo. Tutte le modifiche restano nell'anteprima;
/// il desktop cambia solo con «Applica» (qui o nell'anteprima a schermo intero).
/// </summary>
public partial class WallpaperPage : UserControl
{
    private const string Extensions = "*.jpg;*.jpeg;*.png;*.bmp;*.webp;*.tif;*.tiff;*.gif;*.heic;*.avif;*.jxr";

    private readonly App _app = App.Current;
    private readonly List<(Slider Slider, Func<WallpaperOptions, double> Get)> _sliders = new();
    private readonly List<(RadioButton Button, Func<WallpaperOptions, bool> IsOn)> _pills = new();
    /// <summary>Immagini ricostruite per l'immagine aperta: cambiare stile o cursori non rifà il calcolo.</summary>
    private readonly Dictionary<string, (Task<(PixelImage Image, bool Gpu)> Task, CancellationTokenSource Cancel)> _enhanced = new();

    private WallpaperOptions _options = new();
    private List<WallpaperMonitor> _monitors = new();
    private PixelImage? _source;
    private string? _sourcePath;
    private PixelImage? _result;
    private CancellationTokenSource _renderCancel = new();
    private bool _syncing, _busy, _started;
    private (string, string) _ledColors;

    private AppSettings S => _app.Settings;

    public WallpaperPage()
    {
        InitializeComponent();
        BuildOptions();
        SyncControls();
        UpdateButtons();
        IsVisibleChanged += async (_, _) => { if (IsVisible) await OnShownAsync(); };
        _app.SettingsChanged += () =>
        {
            // lo stile «Colori LED» segue i colori scelti
            if (IsVisible && _options.Style == WallpaperStyle.Duotone && _ledColors != (S.Color1, S.Color2)) RequestRender();
        };
    }

    private async Task OnShownAsync()
    {
        RefreshMonitors();
        if (!_started)
        {
            _started = true;
            await OpenCurrentAsync();
        }
        else if (_result is null) RequestRender(); // dopo ReleaseMemory
    }

    /// <summary>Finestra nascosta nella tray: le immagini grandi non servono, si ricalcolano alla riapertura.</summary>
    public void ReleaseMemory()
    {
        if (_busy) return;
        _renderCancel.Cancel();
        ClearEnhanced();
        _result = null;
        BeforeImage.Source = AfterImage.Source = null;
        UpdateButtons();
    }

    // ---------- Schermi e immagine ----------

    private void RefreshMonitors()
    {
        List<WallpaperMonitor> found;
        try { found = DesktopWallpaper.Monitors(); }
        catch (Exception ex) { Log.Write("Sfondo: schermi non letti: " + ex.Message); found = new(); }
        if (found.Count == 0)
        {
            StatusText.Text = "Nessuno schermo trovato.";
            return;
        }
        if (found.SequenceEqual(_monitors)) return;
        _monitors = found;
        _syncing = true;
        TargetBox.Items.Clear();
        if (found.Count > 1) TargetBox.Items.Add(new ComboBoxItem { Content = "Tutti gli schermi" });
        foreach (var m in found) TargetBox.Items.Add(new ComboBoxItem { Content = m.Label, Tag = m });
        TargetBox.SelectedIndex = 0;
        _syncing = false;
        if (_source is not null) RequestRender();
    }

    private List<WallpaperMonitor> Targets =>
        TargetBox.SelectedItem is ComboBoxItem { Tag: WallpaperMonitor m } ? new() { m } : _monitors;

    private void Target_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_syncing) RequestRender();
    }

    private async void Current_Click(object sender, RoutedEventArgs e) => await OpenCurrentAsync();

    private async Task OpenCurrentAsync()
    {
        if (Targets.Count == 0) return;
        string? path = null;
        try { path = DesktopWallpaper.Current(Targets[0].Id); }
        catch (Exception ex) { Log.Write("Sfondo: attuale non letto: " + ex.Message); }
        if (path is null)
        {
            StatusText.Text = "Lo sfondo attuale non è un'immagine: aprine una.";
            return;
        }
        // uno sfondo creato qui si riapre dall'originale, con le stesse scelte: niente elaborazioni sovrapposte
        if (DesktopWallpaper.IsOurs(path) && File.Exists(S.WallpaperSource))
            await OpenAsync(S.WallpaperSource!, S.Wallpaper);
        else await OpenAsync(path);
    }

    private async void Open_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Scegli un'immagine", Filter = $"Immagini|{Extensions}|Tutti i file|*.*" };
        if (dlg.ShowDialog(Window.GetWindow(this)) == true) await OpenAsync(dlg.FileName);
    }

    private void Page_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = !_busy && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void Page_Drop(object sender, DragEventArgs e)
    {
        if (!_busy && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files) await OpenAsync(files[0]);
    }

    private async Task OpenAsync(string path, WallpaperOptions? options = null)
    {
        StatusText.Text = "Apertura dell'immagine…";
        PixelImage image;
        try { image = await Task.Run(() => PixelImage.Load(path)); }
        catch (Exception ex)
        {
            Log.Write("Sfondo: apertura non riuscita: " + ex.Message);
            StatusText.Text = "Immagine non leggibile: il formato non è supportato o il file è danneggiato.";
            return;
        }
        if (_busy) return;
        _renderCancel.Cancel();
        ClearEnhanced();
        _source = image;
        _sourcePath = path;
        FileText.Text = Path.GetFileName(path);
        FileText.ToolTip = path;
        ShowWhole();
        if (options is not null) _options = options;
        else if (Targets.Count > 0)
            // un'immagine già abbastanza grande non ha bisogno della ricostruzione
            _options = _options with { Enhance = Targets.Any(m => WallpaperProcessor.RequiredScale(image.Width, image.Height, m.Width, m.Height, _options.Fit) > 1.05) };
        SyncControls();
        RequestRender();
    }

    // ---------- Opzioni ----------

    private void BuildOptions()
    {
        AddPill(ModelPills, "wpModel", "Foto", "Conserva la trama naturale", o => o.Model == UpscaleModel.Photo, o => o with { Model = UpscaleModel.Photo });
        AddPill(ModelPills, "wpModel", "Foto rovinata", "Toglie rumore e quadretti della compressione JPEG", o => o.Model == UpscaleModel.Clean, o => o with { Model = UpscaleModel.Clean });
        AddPill(ModelPills, "wpModel", "Disegno / anime", "Linee nitide e campiture pulite", o => o.Model == UpscaleModel.Art, o => o with { Model = UpscaleModel.Art });
        AddSlider(StrengthPanel, "Intensità", 0, o => o.Strength, (o, v) => o with { Strength = v });

        AddPill(FitPills, "wpFit", "Riempi", "Riempie lo schermo ritagliando ciò che avanza", o => o.Fit == WallpaperFit.Fill, o => o with { Fit = WallpaperFit.Fill });
        AddPill(FitPills, "wpFit", "Intera, bordi sfocati", "Mostra tutta l'immagine; ai lati la stessa immagine sfocata", o => o.Fit == WallpaperFit.BlurredBorders, o => o with { Fit = WallpaperFit.BlurredBorders });
        AddSlider(PositionPanel, "Posizione", 0, o => o.Position, (o, v) => o with { Position = v }, 0.5);

        foreach (var (style, label, hint) in WallpaperProcessor.Styles)
            AddPill(StylePills, "wpStyle", label, hint, o => o.Style == style, o => o with { Style = style });
        AddSlider(StylePanel, "Intensità", 0, o => o.StyleAmount, (o, v) => o with { StyleAmount = v }, 1);

        AddSlider(AdjustPanel, "Luminosità", -1, o => o.Brightness, (o, v) => o with { Brightness = v });
        AddSlider(AdjustPanel, "Contrasto", -1, o => o.Contrast, (o, v) => o with { Contrast = v });
        AddSlider(AdjustPanel, "Saturazione", -1, o => o.Saturation, (o, v) => o with { Saturation = v });
        AddSlider(AdjustPanel, "Calore", -1, o => o.Warmth, (o, v) => o with { Warmth = v });
        AddSlider(AdjustPanel, "Nitidezza", 0, o => o.Sharpness, (o, v) => o with { Sharpness = v });
        AddSlider(AdjustPanel, "Sfocatura", 0, o => o.Blur, (o, v) => o with { Blur = v });
        AddSlider(AdjustPanel, "Bagliore", 0, o => o.Glow, (o, v) => o with { Glow = v });
        AddSlider(AdjustPanel, "Vignettatura", 0, o => o.Vignette, (o, v) => o with { Vignette = v });
        AddSlider(AdjustPanel, "Grana", 0, o => o.Grain, (o, v) => o with { Grain = v });
    }

    private void AddPill(Panel panel, string group, string label, string hint, Func<WallpaperOptions, bool> isOn, Func<WallpaperOptions, WallpaperOptions> set)
    {
        var rb = new RadioButton { GroupName = group, Content = label, ToolTip = hint };
        rb.SetResourceReference(StyleProperty, "Pill");
        rb.Checked += (_, _) => Change(set);
        _pills.Add((rb, isOn));
        panel.Children.Add(rb);
    }

    private void AddSlider(Panel panel, string label, double min, Func<WallpaperOptions, double> get, Func<WallpaperOptions, double, WallpaperOptions> set, double? reset = null)
    {
        double initial = reset ?? get(new WallpaperOptions());
        var row = new Grid { Margin = new Thickness(0, 2, 0, 4) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(88) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
        var name = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
        var slider = new Slider { Minimum = min, Maximum = 1, SmallChange = 0.02, LargeChange = 0.1, ToolTip = "Doppio clic sul nome per il valore iniziale" };
        var value = new TextBlock { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, FontSize = 12 };
        value.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        System.Windows.Automation.AutomationProperties.SetName(slider, label);
        void ShowValue() => value.Text = $"{slider.Value * 100:0}";
        slider.ValueChanged += (_, e) =>
        {
            ShowValue();
            // vicino allo zero dei cursori simmetrici si aggancia, altrimenti è difficile tornarci
            double v = min < 0 && Math.Abs(e.NewValue) < 0.03 ? 0 : e.NewValue;
            Change(o => set(o, v));
        };
        name.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) slider.Value = initial; };
        ShowValue();
        Grid.SetColumn(slider, 1);
        Grid.SetColumn(value, 2);
        row.Children.Add(name);
        row.Children.Add(slider);
        row.Children.Add(value);
        panel.Children.Add(row);
        _sliders.Add((slider, get));
    }

    private void Option_Click(object sender, RoutedEventArgs e) => Change(o => o with { Enhance = EnhanceBox.IsChecked == true });

    private void Change(Func<WallpaperOptions, WallpaperOptions> set)
    {
        if (_syncing) return;
        var next = set(_options);
        if (next == _options) return;
        _options = next;
        UpdatePanels();
        RequestRender();
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        _options = new WallpaperOptions
        {
            Enhance = _options.Enhance, Model = _options.Model, Strength = _options.Strength,
            Fit = _options.Fit, Position = _options.Position,
        };
        SyncControls();
        RequestRender();
    }

    private void SyncControls()
    {
        _syncing = true;
        EnhanceBox.IsChecked = _options.Enhance;
        foreach (var (button, isOn) in _pills) button.IsChecked = isOn(_options);
        foreach (var (slider, get) in _sliders) slider.Value = get(_options);
        _syncing = false;
        UpdatePanels();
    }

    private void UpdatePanels()
    {
        EnhancePanel.Visibility = _options.Enhance ? Visibility.Visible : Visibility.Collapsed;
        StylePanel.Visibility = _options.Style != WallpaperStyle.None ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateButtons()
    {
        bool ready = _result is not null && !_busy;
        ApplyButton.IsEnabled = SaveButton.IsEnabled = FullButton.IsEnabled = ZoomButton.IsEnabled = ready;
        RestoreButton.IsEnabled = !_busy;
        RestoreButton.Visibility = S.WallpaperBackup is { Images.Count: > 0 } ? Visibility.Visible : Visibility.Collapsed;
        Options.IsEnabled = TargetBox.IsEnabled = !_busy;
        var stage = _result is null ? Visibility.Collapsed : Visibility.Visible;
        Stage.Visibility = BeforeTag.Visibility = AfterTag.Visibility = stage;
        EmptyText.Visibility = _result is null ? Visibility.Visible : Visibility.Collapsed;
        EmptyText.Text = _source is null ? "Apri o trascina qui un'immagine" : "Preparazione dell'anteprima…";
    }

    // ---------- Calcolo ----------

    private void ClearEnhanced()
    {
        foreach (var (_, cancel) in _enhanced.Values) cancel.Cancel();
        _enhanced.Clear();
    }

    /// <summary>Immagine ricostruita per uno schermo; il calcolo in corso per altre scelte viene interrotto.</summary>
    private Task<(PixelImage Image, bool Gpu)> EnhancedAsync(PixelImage source, WallpaperOptions o, WallpaperMonitor m)
    {
        string key = $"{o.Model}|{o.Fit}|{m.Width}x{m.Height}";
        if (_enhanced.TryGetValue(key, out var hit) && !hit.Task.IsFaulted && !hit.Task.IsCanceled) return hit.Task;
        foreach (var old in _enhanced.Where(e => !e.Value.Task.IsCompleted).ToList())
        {
            old.Value.Cancel.Cancel();
            _enhanced.Remove(old.Key);
        }
        while (_enhanced.Count >= 4) _enhanced.Remove(_enhanced.Keys.First()); // decine di MB l'una
        var cancel = new CancellationTokenSource();
        var progress = new Progress<double>(v => { if (!cancel.IsCancellationRequested) ProgressScale.ScaleX = v; });
        ProgressScale.ScaleX = 0;
        var task = WallpaperProcessor.EnhanceAsync(source, o.Model, m.Width, m.Height, o.Fit, progress, cancel.Token);
        _enhanced[key] = (task, cancel);
        return task;
    }

    private PixelImage Compose(PixelImage source, PixelImage? enhanced, WallpaperOptions o, WallpaperMonitor m, Rgb c1, Rgb c2, CancellationToken cancel, out PixelImage before)
    {
        before = WallpaperProcessor.Fit(source, m.Width, m.Height, o.Fit, o.Position);
        cancel.ThrowIfCancellationRequested();
        var image = enhanced is null ? before
            : WallpaperProcessor.Mix(before, WallpaperProcessor.Fit(enhanced, m.Width, m.Height, o.Fit, o.Position), o.Strength);
        cancel.ThrowIfCancellationRequested();
        return WallpaperProcessor.Render(image, o, c1, c2, cancel);
    }

    /// <summary>Aggiorna l'anteprima poco dopo l'ultima modifica.</summary>
    private async void RequestRender(string status = "Anteprima: lo sfondo non è ancora cambiato.")
    {
        _renderCancel.Cancel();
        var cts = _renderCancel = new CancellationTokenSource();
        var cancel = cts.Token;
        if (_source is not { } source || Targets.Count == 0 || _busy) return;
        var monitor = Targets[0];
        var o = _options;
        var (c1, c2) = (S.Primary, S.Secondary);
        _ledColors = (S.Color1, S.Color2);
        double need = WallpaperProcessor.RequiredScale(source.Width, source.Height, monitor.Width, monitor.Height, o.Fit);
        SizeText.Text = $"{source.Width}×{source.Height} su {monitor.Width}×{monitor.Height}: "
            + (need > 1.05 ? $"va ingrandita {need:0.0} volte, senza ricostruzione perde nitidezza." : "la risoluzione è già sufficiente.");

        try
        {
            await Task.Delay(90, cancel);
            async Task Show(PixelImage? enhanced)
            {
                var (before, after, bmpBefore, bmpAfter, palette) = await Task.Run(() =>
                {
                    var a = Compose(source, enhanced, o, monitor, c1, c2, cancel, out var b);
                    return (b, a, b.ToBitmap(), a.ToBitmap(), WallpaperProcessor.Palette(a));
                }, cancel);
                cancel.ThrowIfCancellationRequested();
                _result = after;
                BeforeImage.Source = bmpBefore;
                AfterImage.Source = bmpAfter;
                Led1.Fill = Brush(palette.First);
                Led2.Fill = Brush(palette.Second);
                UpdateButtons();
                LayoutStage();
            }

            if (!o.Enhance)
            {
                ProgressBox.Visibility = Visibility.Hidden;
                await Show(null);
                StatusText.Text = status;
                return;
            }
            var task = EnhancedAsync(source, o, monitor);
            if (!task.IsCompleted)
            {
                StatusText.Text = "Ricostruzione dei dettagli…";
                ProgressBox.Visibility = Visibility.Visible;
                await Show(null); // intanto si vedono già stile e regolazioni
            }
            var (image, gpu) = await task;
            cancel.ThrowIfCancellationRequested();
            await Show(image);
            ProgressBox.Visibility = Visibility.Hidden;
            StatusText.Text = status + (gpu ? "" : " (calcolata dal processore)");
        }
        catch (OperationCanceledException) { /* sostituita da una richiesta più recente */ }
        catch (Exception ex)
        {
            if (cancel.IsCancellationRequested) return;
            ProgressBox.Visibility = Visibility.Hidden;
            Log.Write("Sfondo: anteprima non riuscita: " + ex);
            StatusText.Text = "Elaborazione non riuscita: " + ex.Message.Trim();
        }
    }

    private static SolidColorBrush Brush(Rgb c) => new(Color.FromRgb(c.R, c.G, c.B));

    // ---------- Conferma ----------

    private async void Apply_Click(object sender, RoutedEventArgs e) => await ApplyAsync();

    private async Task ApplyAsync()
    {
        if (_busy || _source is not { } source || Targets.Count == 0) return;
        var o = _options;
        var targets = Targets;
        var (c1, c2) = (S.Primary, S.Secondary);
        SetBusy(true, "Preparazione dello sfondo…");
        try
        {
            Directory.CreateDirectory(DesktopWallpaper.Folder);
            var files = new Dictionary<string, string>();
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"); // nome nuovo: Windows non rilegge un file già impostato
            PixelImage? first = null;
            foreach (var m in targets)
            {
                var enhanced = o.Enhance ? (await EnhancedAsync(source, o, m)).Image : null;
                string file = Path.Combine(DesktopWallpaper.Folder, $"sfondo-{stamp}-{m.Number}.png");
                var image = await Task.Run(() =>
                {
                    var r = Compose(source, enhanced, o, m, c1, c2, default, out _);
                    r.Save(file);
                    return r;
                });
                first ??= image;
                files[m.Id] = file;
            }

            RememberPrevious();
            DesktopWallpaper.Apply(files);
            S.Wallpaper = o;
            S.WallpaperSource = _sourcePath;
            if (LedBox.IsChecked == true)
            {
                var (a, b) = WallpaperProcessor.Palette(first!);
                S.Color1 = a.ToHex();
                S.Color2 = b.ToHex();
                var fx = Effects.Info(S.Effect);
                if (!fx.UsesColor1 && !fx.UsesColor2) S.Effect = EffectKind.Gradient;
            }
            _app.NotifySettingsChanged();
            S.Save(); // subito: contiene lo sfondo da ripristinare
            DesktopWallpaper.CleanUp();
            SetBusy(false, "Sfondo applicato.");
        }
        catch (Exception ex)
        {
            Log.Write("Sfondo: applicazione non riuscita: " + ex);
            SetBusy(false, "Sfondo non applicato: " + ex.Message.Trim());
        }
    }

    /// <summary>Annota gli sfondi non creati da noi, così si possono ripristinare anche dopo più modifiche.</summary>
    private void RememberPrevious()
    {
        var now = DesktopWallpaper.Backup();
        var foreign = now.Images.Where(i => !DesktopWallpaper.IsOurs(i.Value)).ToList();
        if (foreign.Count == 0) return;
        S.WallpaperBackup ??= new WallpaperBackup { Position = now.Position };
        foreach (var (id, path) in foreign) S.WallpaperBackup.Images[id] = path;
    }

    private void Restore_Click(object sender, RoutedEventArgs e)
    {
        if (S.WallpaperBackup is not { } backup) return;
        try
        {
            DesktopWallpaper.Restore(backup);
            S.WallpaperBackup = null;
            _app.NotifySettingsChanged();
            DesktopWallpaper.CleanUp();
            StatusText.Text = "Sfondo precedente ripristinato.";
        }
        catch (Exception ex)
        {
            Log.Write("Sfondo: ripristino non riuscito: " + ex);
            StatusText.Text = "Ripristino non riuscito: " + ex.Message.Trim();
        }
        UpdateButtons();
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Salva l'immagine", Filter = "PNG|*.png|JPEG|*.jpg",
            FileName = Path.GetFileNameWithoutExtension(_sourcePath) + "-migliorata"
        };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true || Targets.Count == 0 || _source is not { } source) return;
        var o = _options;
        var m = Targets[0];
        var (c1, c2) = (S.Primary, S.Secondary);
        SetBusy(true, "Salvataggio…");
        try
        {
            var enhanced = o.Enhance ? (await EnhancedAsync(source, o, m)).Image : null;
            await Task.Run(() => Compose(source, enhanced, o, m, c1, c2, default, out _).Save(dlg.FileName));
            SetBusy(false, "Immagine salvata.");
        }
        catch (Exception ex) { SetBusy(false, "Salvataggio non riuscito: " + ex.Message.Trim()); }
    }

    private void SetBusy(bool busy, string status)
    {
        _busy = busy;
        if (busy) _renderCancel.Cancel(); // l'anteprima in corso si ferma, la ricostruzione già avviata serve ancora
        ProgressBox.Visibility = busy && _options.Enhance ? Visibility.Visible : Visibility.Hidden;
        UpdateButtons();
        if (busy) StatusText.Text = status;
        else RequestRender(status); // l'anteprima poteva essere stata interrotta a metà
    }

    private async void FullScreen_Click(object sender, RoutedEventArgs e)
    {
        if (Targets.Count == 0 || AfterImage.Source is not BitmapSource after || BeforeImage.Source is not BitmapSource before) return;
        var preview = new WallpaperPreviewWindow(Targets[0], before, after) { Owner = Window.GetWindow(this) };
        if (preview.ShowDialog() == true) await ApplyAsync();
    }

    // ---------- Confronto prima/dopo ----------

    private double _split = 0.5, _zoom; // _zoom 0 = immagine intera, altrimenti pixel dello schermo per pixel dell'immagine
    private Point _pan = new(0.5, 0.5); // punto dell'immagine al centro
    private Point _dragStart, _panStart;
    private enum DragMode { None, Split, Pan }
    private DragMode _drag;

    private double PixelSize => 1 / VisualTreeHelper.GetDpi(this).DpiScaleX;

    private double FitScale => _result is null ? 1 : Math.Min(Stage.ActualWidth / _result.Width, Stage.ActualHeight / _result.Height);

    private void ShowWhole()
    {
        _zoom = 0;
        _pan = new Point(0.5, 0.5);
        ZoomButton.Content = "Zoom 100%";
    }

    private void LayoutStage()
    {
        double vw = Stage.ActualWidth, vh = Stage.ActualHeight;
        if (_result is null || vw < 1 || vh < 1) return;
        double scale = _zoom == 0 ? FitScale : _zoom * PixelSize;
        double w = _result.Width * scale, h = _result.Height * scale;
        double Place(double view, double size, ref double center)
        {
            if (size <= view) { center = 0.5; return (view - size) / 2; }
            center = Math.Clamp(center, view / 2 / size, 1 - view / 2 / size);
            return view / 2 - center * size;
        }
        double px = _pan.X, py = _pan.Y;
        double x = Place(vw, w, ref px), y = Place(vh, h, ref py);
        _pan = new Point(px, py);
        foreach (var img in new[] { AfterImage, BeforeImage })
        {
            img.Width = w;
            img.Height = h;
            Canvas.SetLeft(img, x);
            Canvas.SetTop(img, y);
        }
        double left = Math.Max(0, x), right = Math.Min(vw, x + w), line = left + (right - left) * _split;
        BeforeImage.Clip = new RectangleGeometry(new Rect(0, 0, Math.Max(0, line - x), h));
        SplitLine.Height = Math.Min(vh, h);
        Canvas.SetLeft(SplitLine, line - 1);
        Canvas.SetTop(SplitLine, Math.Max(0, y));
        Canvas.SetLeft(SplitHandle, line - 15);
        Canvas.SetTop(SplitHandle, vh / 2 - 15);
    }

    private void Viewport_SizeChanged(object sender, SizeChangedEventArgs e) => LayoutStage();

    private void Zoom_Click(object sender, RoutedEventArgs e)
    {
        if (_zoom == 0) { _zoom = 1; ZoomButton.Content = "Intera"; }
        else ShowWhole();
        LayoutStage();
    }

    private void Viewport_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_result is null) return;
        _dragStart = e.GetPosition(Stage);
        _panStart = _pan;
        _drag = _zoom == 0 || Math.Abs(_dragStart.X - Canvas.GetLeft(SplitLine)) < 18 ? DragMode.Split : DragMode.Pan;
        Viewport.CaptureMouse();
        Viewport_MouseMove(sender, e);
    }

    private void Viewport_MouseMove(object sender, MouseEventArgs e)
    {
        var p = e.GetPosition(Stage);
        if (_drag == DragMode.None)
        {
            Viewport.Cursor = _zoom == 0 || Math.Abs(p.X - Canvas.GetLeft(SplitLine)) < 18 ? Cursors.SizeWE : Cursors.SizeAll;
            return;
        }
        if (_drag == DragMode.Split)
        {
            double left = Math.Max(0, Canvas.GetLeft(AfterImage)), right = Math.Min(Stage.ActualWidth, Canvas.GetLeft(AfterImage) + AfterImage.Width);
            _split = Math.Clamp((p.X - left) / Math.Max(1, right - left), 0, 1);
        }
        else _pan = new Point(_panStart.X - (p.X - _dragStart.X) / AfterImage.Width, _panStart.Y - (p.Y - _dragStart.Y) / AfterImage.Height);
        LayoutStage();
    }

    private void Viewport_MouseUp(object sender, MouseButtonEventArgs e)
    {
        _drag = DragMode.None;
        Viewport.ReleaseMouseCapture();
    }

    private void Viewport_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_result is null) return;
        double fit = FitScale / PixelSize, from = _zoom == 0 ? fit : _zoom;
        double to = Math.Min(4, from * (e.Delta > 0 ? 1.25 : 0.8));
        if (to <= fit * 1.01) ShowWhole();
        else
        {
            // il punto sotto il cursore resta fermo
            var p = e.GetPosition(AfterImage);
            double u = Math.Clamp(p.X / AfterImage.Width, 0, 1), v = Math.Clamp(p.Y / AfterImage.Height, 0, 1);
            _pan = new Point(u + (_pan.X - u) * from / to, v + (_pan.Y - v) * from / to);
            _zoom = to;
            ZoomButton.Content = "Intera";
        }
        LayoutStage();
        e.Handled = true;
    }
}
