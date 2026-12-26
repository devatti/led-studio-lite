using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using LedStudio.Core;

namespace LedStudio;

/// <summary>
/// Avvio: istanza singola, icona nella tray, effetti in background. Con --tray (avvio automatico
/// all'accesso) la finestra non viene mostrata. Chiudere la finestra la nasconde soltanto:
/// si esce dal menu dell'icona nella tray.
/// </summary>
public partial class App : Application
{
    private const string MutexName = @"Local\LedStudio.SingleInstance";
    private const string ShowEventName = @"Local\LedStudio.Show";

    private Mutex? _mutex;
    private EventWaitHandle? _showEvent;
    private TrayIcon? _tray;
    private MainWindow? _window;
    private DispatcherTimer? _saveTimer;
    private bool _exiting;

    public static new App Current => (App)Application.Current;

    public AppSettings Settings { get; private set; } = null!;
    public DeviceManager Devices { get; private set; } = null!;
    public EffectEngine Engine { get; private set; } = null!;

    /// <summary>Le impostazioni sono cambiate (dalla finestra o dalla tray).</summary>
    public event Action? SettingsChanged;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // copie di servizio, senza finestra: icone con diritti di amministratore e ripristino alla disinstallazione
        if (e.Args.Length == 2 && e.Args[0] == WindowsIcons.AdminArgument) { Shutdown(WindowsIcons.RunAdmin(e.Args[1])); return; }
        if (e.Args.Length == 1 && e.Args[0] == WindowsIcons.RestoreArgument)
        {
            bool restored = true;
            try { if (WindowsIcons.HasBackup) restored = WindowsIcons.RestoreAsync().GetAwaiter().GetResult(); }
            catch (Exception ex) { restored = false; Log.Write("Icone: ripristino non riuscito: " + ex.Message); }
            Shutdown(restored ? 0 : 1);
            return;
        }

        _mutex = new Mutex(true, MutexName, out bool first);
        if (!first)
        {
            // già in esecuzione: chiedi all'altra istanza di mostrare la finestra
            try { EventWaitHandle.OpenExisting(ShowEventName).Set(); } catch { }
            Shutdown();
            return;
        }
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        var listener = new Thread(() =>
        {
            while (_showEvent.WaitOne())
            {
                if (_exiting) return;
                Dispatcher.BeginInvoke(ShowMainWindow);
            }
        }) { IsBackground = true, Name = "ShowListener" };
        listener.Start();

        DispatcherUnhandledException += (_, args) => { args.Handled = true; };

        Settings = AppSettings.Load();
        Themes.Apply(Settings.Theme);
        Devices = new DeviceManager(Settings);
        Engine = new EffectEngine(Devices, Settings);
        AutoStart.RefreshPath();

        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); Settings.Save(); PersistIdleIfChanged(); };

        _tray = new TrayIcon(this);
        UpdateWindowIcons();
        _taskbar = new TaskbarWatcher(() => !_exiting && IconFilterActive);
        if (IconFilterActive) _taskbar.Schedule(); // all'accesso la barra può essere nata prima di noi
        Engine.Start();
        Devices.DevicesChanged += PersistIdleIfChanged; // anche quando OpenRGB si collega dopo l'avvio
        _ = Task.Run(Devices.RefreshAsync);
        Devices.StartWatching(TimeSpan.FromSeconds(15));
        // spegnimento/riavvio/disconnessione: lascia ai dispositivi l'effetto «a riposo».
        // Il punto principale è OnSessionEnding (WPF chiude l'app subito dopo, e con lei la finestra di
        // SystemEvents sullo stesso thread); SystemEvents resta come riserva.
        Microsoft.Win32.SystemEvents.SessionEnding += (_, _) => OnWindowsSessionEnding("SystemEvents");
        Log.Write($"Avvio {typeof(App).Assembly.GetName().Version} {string.Join(' ', e.Args)}");

        bool startInTray = e.Args.Any(a => a.Equals("--tray", StringComparison.OrdinalIgnoreCase)
                                        || a.Equals("/tray", StringComparison.OrdinalIgnoreCase));
        if (!startInTray) ShowMainWindow();
    }

    private readonly WindowIconTinter _windowIcons = new();
    private TaskbarWatcher? _taskbar;

    private bool IconFilterActive => Settings.IconTint.Enabled && Settings.IconTintColor is not null;

    /// <summary>Avvia, aggiorna o ferma il filtro sulle icone dei programmi aperti, secondo le impostazioni applicate.</summary>
    public void UpdateWindowIcons()
    {
        if (Settings.IconTint is { Enabled: true, Running: true } o && Rgb.TryParseHex(Settings.IconTintColor, out var color))
            _windowIcons.Start(color, o.Style, o.Amount);
        else _windowIcons.Stop();
    }

    public void ShowMainWindow()
    {
        if (_exiting) return;
        _window ??= new MainWindow();
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
        _window.Topmost = true;  // porta davvero in primo piano anche se avviata da un'altra istanza
        _window.Topmost = false;
        _window.Focus();
    }

    /// <summary>Notifica un cambio di impostazioni e programma il salvataggio.</summary>
    public void NotifySettingsChanged()
    {
        if (Settings.Effect != EffectKind.Off) Settings.LastOnEffect = Settings.Effect;
        Engine.Invalidate();
        _saveTimer?.Stop();
        _saveTimer?.Start();
        SettingsChanged?.Invoke();
    }

    public void SetEffect(EffectKind effect)
    {
        Settings.Effect = effect;
        NotifySettingsChanged();
    }

    public void ApplyPreset(LightPreset preset)
    {
        preset.ApplyTo(Settings);
        NotifySettingsChanged();
    }

    /// <summary>Salva le impostazioni correnti come preset; con lo stesso nome lo sovrascrive.</summary>
    public void SavePreset(string name)
    {
        name = name.Trim();
        if (name.Length == 0) return;
        var preset = LightPreset.From(Settings, name);
        int i = Settings.Presets.FindIndex(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        if (i >= 0) Settings.Presets[i] = preset; else Settings.Presets.Add(preset);
        NotifySettingsChanged();
    }

    public void DeletePreset(LightPreset preset)
    {
        Settings.Presets.Remove(preset);
        NotifySettingsChanged();
    }

    public void ToggleLights() =>
        SetEffect(Settings.Effect == EffectKind.Off ? Settings.LastOnEffect : EffectKind.Off);

    /// <summary>Al primo nascondimento spiega che l'app resta attiva nella tray.</summary>
    public void OnWindowHidden()
    {
        if (Settings.TrayHintShown) return;
        Settings.TrayHintShown = true;
        Settings.Save();
        _tray?.ShowBalloon("LED Studio Lite è ancora attivo",
            "Continua a gestire i LED in background. Usa l'icona nell'area di notifica per riaprirlo o uscire.");
    }

    public void ExitApplication()
    {
        if (_exiting) return;
        _exiting = true;
        _showEvent?.Set();
        _taskbar?.Dispose();
        _windowIcons.Stop(); // le finestre aperte riprendono la loro icona
        ApplyIdleDefault();
        Engine.Stop();
        Settings.Save();
        _tray?.Dispose();
        if (_window is not null)
        {
            _window.AllowClose = true;
            _window.Close();
        }
        Devices.Dispose();
        Shutdown();
    }

    private int _idleApplied;

    /// <summary>
    /// Se attivo, ferma gli effetti e mette sui dispositivi la modalità hardware «a riposo», che il
    /// controller esegue da solo ad app chiusa. Sincrono: serve all'uscita e allo spegnimento.
    /// Può arrivare da più thread (WPF, SystemEvents): viene eseguito una volta sola.
    /// </summary>
    private void ApplyIdleDefault()
    {
        if (!Settings.IdleEnabled) { Log.Write("Effetto a riposo disattivato"); return; }
        if (Interlocked.Exchange(ref _idleApplied, 1) == 1) return;
        Engine.Paused = true;
        Thread.Sleep(120); // lascia finire l'eventuale frame in invio
        Log.Write($"Effetto a riposo {Settings.IdleEffect} {Settings.IdleRgb.ToHex()}");
        try
        {
            var task = Task.Run(async () =>
            {
                Devices.AsusHid.ApplyIdle(Settings.IdleEffect, Settings.IdleRgb, save: false); // già salvato da PersistIdleIfChanged
                await Devices.OpenRgb.ApplyIdleAsync(Settings.IdleEffect, Settings.IdleRgb, true);
            });
            Log.Write(task.Wait(3000) ? "Effetto a riposo applicato" : "Effetto a riposo: tempo scaduto");
        }
        catch (Exception ex) { Log.Write("Effetto a riposo: errore " + ex.Message); }
    }

    private string? _persistedIdle;

    /// <summary>
    /// Scrive subito l'effetto «a riposo» nelle periferiche che lo salvano (Razer), all'avvio e quando cambia:
    /// così resta anche se l'app viene chiusa in modo brusco o il PC si spegne senza passare dall'uscita.
    /// </summary>
    private void PersistIdleIfChanged()
    {
        if (!Settings.IdleEnabled) { _persistedIdle = null; return; }
        var fx = Settings.IdleEffect;
        var color = Settings.IdleRgb;
        string key = $"{fx}|{color.ToHex()}|{Devices.Devices.Count}";
        if (key == _persistedIdle) return;
        _persistedIdle = key;
        _ = Task.Run(() =>
        {
            Devices.OpenRgb.PersistIdle(fx, color);
            Devices.AsusHid.ApplyIdle(fx, color, save: true); // in memoria; poi gli effetti riprendono in modalità Direct
        });
    }

    /// <summary>Mostra per qualche secondo l'effetto «a riposo» sui dispositivi, poi riprende gli effetti.</summary>
    public async Task<System.Collections.Generic.List<IdleSupport>> TestIdleDefaultAsync(int seconds = 5)
    {
        Engine.Paused = true;
        try
        {
            await Task.Delay(120);
            var result = await Task.Run(() => Devices.OpenRgb.ApplyIdleAsync(Settings.IdleEffect, Settings.IdleRgb, true));
            result.AddRange(Devices.AsusHid.ApplyIdle(Settings.IdleEffect, Settings.IdleRgb, save: false));
            await Task.Delay(seconds * 1000);
            return result;
        }
        finally
        {
            Engine.Invalidate();
            Engine.Paused = false;
        }
    }

    /// <summary>
    /// Windows chiede di chiudere la sessione (spegnimento, riavvio, disconnessione). WPF per impostazione
    /// predefinita chiude l'app appena questo evento ritorna: l'effetto «a riposo» va applicato qui,
    /// altrimenti la tastiera resta in modalità custom e dopo il riavvio è spenta.
    /// </summary>
    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        OnWindowsSessionEnding("WPF " + e.ReasonSessionEnding);
        base.OnSessionEnding(e);
    }

    private void OnWindowsSessionEnding(string source)
    {
        Log.Write($"Fine sessione ({source})");
        Devices.Aura.Release(); // Armoury Crate rimette subito il suo effetto (veloce, prima dell'effetto a riposo)
        ApplyIdleDefault();
        try { Settings.Save(); } catch { }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Log.Write("Uscita");
        _tray?.Dispose();
        try { _mutex?.ReleaseMutex(); } catch { }
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
