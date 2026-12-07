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
        menu.Items.Add(new Forms.ToolStripMenuItem("Apri LED Studio Lite", null, (_, _) => _app.ShowMainWindow()) { Font = new Font(menu.Font, FontStyle.Bold) });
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
        menu.Opening += (_, _) => { UpdateMenu(); ApplyTheme(menu); };

        _icon = new Forms.NotifyIcon
        {
            Icon = LoadIcon(),
            Text = "LED Studio Lite",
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

    /// <summary>Menu scuro con i colori del tema corrente.</summary>
    private static void ApplyTheme(Forms.ContextMenuStrip menu)
    {
        var t = Themes.Current;
        menu.Renderer = new Forms.ToolStripProfessionalRenderer(new ThemedColorTable(t)) { RoundedEdges = false };
        menu.BackColor = ThemedColorTable.D(t.Panel2);
        void Paint(Forms.ToolStripItemCollection items)
        {
            foreach (Forms.ToolStripItem item in items)
            {
                item.ForeColor = item.Enabled ? ThemedColorTable.D(t.Text) : ThemedColorTable.D(t.Muted);
                item.BackColor = ThemedColorTable.D(t.Panel2);
                if (item is Forms.ToolStripMenuItem mi && mi.HasDropDownItems)
                {
                    mi.DropDown.BackColor = ThemedColorTable.D(t.Panel2);
                    Paint(mi.DropDownItems);
                }
            }
        }
        Paint(menu.Items);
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

/// <summary>Colori del menu della tray presi dal tema dell'interfaccia.</summary>
internal sealed class ThemedColorTable : Forms.ProfessionalColorTable
{
    private readonly Color _bg, _border, _hover, _accent;

    public ThemedColorTable(AppTheme t)
    {
        UseSystemColors = false;
        _bg = D(t.Panel2);
        _border = D(t.Border);
        _accent = D(t.Accent1);
        _hover = Color.FromArgb(_bg.R + (_accent.R - _bg.R) / 4, _bg.G + (_accent.G - _bg.G) / 4, _bg.B + (_accent.B - _bg.B) / 4);
    }

    public static Color D(string hex) => ColorTranslator.FromHtml(hex.Length == 9 ? "#" + hex[3..] : hex);

    public override Color ToolStripDropDownBackground => _bg;
    public override Color MenuBorder => _border;
    public override Color MenuItemBorder => _accent;
    public override Color MenuItemSelected => _hover;
    public override Color MenuItemSelectedGradientBegin => _hover;
    public override Color MenuItemSelectedGradientEnd => _hover;
    public override Color MenuItemPressedGradientBegin => _hover;
    public override Color MenuItemPressedGradientEnd => _hover;
    public override Color ImageMarginGradientBegin => _bg;
    public override Color ImageMarginGradientMiddle => _bg;
    public override Color ImageMarginGradientEnd => _bg;
    public override Color SeparatorDark => _border;
    public override Color SeparatorLight => _border;
    public override Color CheckBackground => _accent;
    public override Color CheckSelectedBackground => _accent;
    public override Color CheckPressedBackground => _accent;
}
