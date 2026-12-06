using System;
using System.Drawing;
using LedStudio.Core;
using Forms = System.Windows.Forms;

namespace LedStudio;

/// <summary>Icona nell'area di notifica con menu rapido (effetti, accendi/spegni, avvio automatico, esci).</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly App _app;
    private readonly Forms.NotifyIcon _icon;
    private readonly Forms.ToolStripMenuItem _toggle;
    private readonly Forms.ToolStripMenuItem _autostart;
    private readonly Forms.ToolStripMenuItem _effects;

    private static readonly (EffectKind Kind, string Label)[] EffectItems =
    {
        (EffectKind.Static, "Statico"), (EffectKind.Breathing, "Respiro"), (EffectKind.ColorCycle, "Ciclo colori"),
        (EffectKind.Rainbow, "Arcobaleno"), (EffectKind.Wave, "Onda"),
    };

    public TrayIcon(App app)
    {
        _app = app;

        var menu = new Forms.ContextMenuStrip { ShowImageMargin = false, ShowCheckMargin = true };
        menu.Items.Add(new Forms.ToolStripMenuItem("Apri LED Studio", null, (_, _) => _app.ShowMainWindow()) { Font = new Font(menu.Font, FontStyle.Bold) });
        menu.Items.Add(new Forms.ToolStripSeparator());
        _toggle = new Forms.ToolStripMenuItem("LED accesi", null, (_, _) => _app.ToggleLights());
        menu.Items.Add(_toggle);
        _effects = new Forms.ToolStripMenuItem("Effetto");
        foreach (var (kind, label) in EffectItems)
            _effects.DropDownItems.Add(new Forms.ToolStripMenuItem(label, null, (_, _) => _app.SetEffect(kind)) { Tag = kind });
        menu.Items.Add(_effects);
        menu.Items.Add(new Forms.ToolStripSeparator());
        _autostart = new Forms.ToolStripMenuItem("Avvia con Windows", null, (_, _) => ToggleAutostart());
        menu.Items.Add(_autostart);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(new Forms.ToolStripMenuItem("Esci", null, (_, _) => _app.ExitApplication()));
        menu.Opening += (_, _) => UpdateMenu();

        _icon = new Forms.NotifyIcon
        {
            Icon = LoadIcon(),
            Text = "LED Studio",
            ContextMenuStrip = menu,
            Visible = true
        };
        _icon.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) _app.ShowMainWindow(); };
    }

    private static Icon LoadIcon()
    {
        try
        {
            var res = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/LedStudio.ico"));
            if (res is not null)
                using (res.Stream)
                    return new Icon(res.Stream, Forms.SystemInformation.SmallIconSize);
        }
        catch { }
        return SystemIcons.Application;
    }

    private void UpdateMenu()
    {
        var s = _app.Settings;
        bool on = s.Effect != EffectKind.Off;
        _toggle.Checked = on;
        _toggle.Text = on ? "LED accesi" : "LED spenti (clic per accendere)";
        foreach (Forms.ToolStripMenuItem item in _effects.DropDownItems)
            item.Checked = item.Tag is EffectKind k && k == s.Effect;
        _autostart.Checked = AutoStart.IsEnabled;
    }

    private void ToggleAutostart()
    {
        try { AutoStart.Set(!AutoStart.IsEnabled); } catch { }
        _app.NotifySettingsChanged();
    }

    public void ShowBalloon(string title, string text) =>
        _icon.ShowBalloonTip(5000, title, text, Forms.ToolTipIcon.Info);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
