using System;
using System.Drawing;
using System.Linq;
using LedStudio.Core;
using Forms = System.Windows.Forms;

namespace LedStudio;

/// <summary>Icona nell'area di notifica con menu rapido (preset, effetti, accendi/spegni, avvio automatico, esci).</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly App _app;
    private readonly Forms.NotifyIcon _icon;
    private readonly Forms.ToolStripMenuItem _toggle;
    private readonly Forms.ToolStripMenuItem _autostart;
    private readonly Forms.ToolStripMenuItem _presets;
    private readonly Forms.ToolStripMenuItem _effects;

    public TrayIcon(App app)
    {
        _app = app;

        var menu = new Forms.ContextMenuStrip { ShowImageMargin = false, ShowCheckMargin = true };
        menu.Items.Add(new Forms.ToolStripMenuItem("Apri LED Studio", null, (_, _) => _app.ShowMainWindow()) { Font = new Font(menu.Font, FontStyle.Bold) });
        menu.Items.Add(new Forms.ToolStripSeparator());
        _toggle = new Forms.ToolStripMenuItem("LED accesi", null, (_, _) => _app.ToggleLights());
        menu.Items.Add(_toggle);
        _presets = new Forms.ToolStripMenuItem("Preset");
        menu.Items.Add(_presets);
        _effects = new Forms.ToolStripMenuItem("Effetto");
        foreach (var group in Effects.All.Where(e => e.Kind != EffectKind.Off).GroupBy(e => e.Group))
        {
            var sub = new Forms.ToolStripMenuItem(Effects.GroupLabel(group.Key));
            foreach (var fx in group)
            {
                var kind = fx.Kind;
                sub.DropDownItems.Add(new Forms.ToolStripMenuItem(fx.Label, null, (_, _) => _app.SetEffect(kind)) { Tag = kind });
            }
            _effects.DropDownItems.Add(sub);
        }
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

        _presets.DropDownItems.Clear();
        foreach (var p in s.Presets)
        {
            var preset = p;
            _presets.DropDownItems.Add(new Forms.ToolStripMenuItem(p.Name, null, (_, _) => _app.ApplyPreset(preset)) { Checked = p.Matches(s) });
        }
        if (s.Presets.Count == 0) _presets.DropDownItems.Add(new Forms.ToolStripMenuItem("Nessun preset salvato") { Enabled = false });

        foreach (Forms.ToolStripMenuItem group in _effects.DropDownItems)
        {
            bool any = false;
            foreach (Forms.ToolStripMenuItem item in group.DropDownItems)
            {
                item.Checked = item.Tag is EffectKind k && k == s.Effect;
                any |= item.Checked;
            }
            group.Checked = any;
        }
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
