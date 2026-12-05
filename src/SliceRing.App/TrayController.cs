using System;
using System.Drawing;
using System.Drawing.Text;
using System.Windows.Forms;
using SliceRing.Core.Logging;

namespace SliceRing.App;

/// <summary>
/// Manages the silent Windows system tray icon and its dark-themed context menu.
/// </summary>
public sealed class TrayController : IDisposable
{
    // Same values as Themes/Tokens.xaml (WinForms can't read WPF resources).
    private static readonly Color MenuBack = Color.FromArgb(0x18, 0x1C, 0x22);
    private static readonly Color MenuHover = Color.FromArgb(0x23, 0x2A, 0x34);
    private static readonly Color MenuBorder = Color.FromArgb(0x32, 0x3A, 0x46);
    private static readonly Color MenuSeparator = Color.FromArgb(0x22, 0x28, 0x31);
    private static readonly Color MenuText = Color.FromArgb(0xEC, 0xEF, 0xF4);
    private static readonly Color MenuMuted = Color.FromArgb(0x8F, 0x99, 0xA8);
    private static readonly Color MenuAccent = Color.FromArgb(0x5E, 0xEA, 0xD4);

    private readonly NotifyIcon _notifyIcon;
    private readonly Icon _trayIcon;
    private readonly ToolStripMenuItem _startupMenuItem;
    private readonly ContextMenuStrip _menu;
    private bool _suppressStartupEvent;

    public event Action? OpenSettingsRequested;
    public event Action? OpenPluginsFolderRequested;
    public event Action? OpenLogRequested;
    public event Action? TestWheelRequested;
    public event Action<bool>? StartWithWindowsToggled;
    public event Action? ExitRequested;

    public TrayController(bool startWithWindows)
    {
        _trayIcon = LoadTrayIcon();
        _notifyIcon = new NotifyIcon
        {
            Icon = _trayIcon,
            Text = "SliceRing — Hold. Spin. Done.",
            Visible = true
        };

        _menu = new ContextMenuStrip
        {
            Renderer = new DarkMenuRenderer(),
            BackColor = MenuBack,
            ForeColor = MenuText,
            Font = new Font("Segoe UI", 9.5f),
            ShowImageMargin = true,
            Padding = new Padding(0, 4, 0, 4)
        };

        var header = new ToolStripMenuItem("SliceRing — Hold. Spin. Done.") { Enabled = false };
        _menu.Items.Add(header);
        _menu.Items.Add(new ToolStripSeparator());

        var settingsItem = Item("Open SliceRing…", "", () => OpenSettingsRequested?.Invoke());
        var previewItem = Item("Preview Radial Wheel", "", () => TestWheelRequested?.Invoke());
        var pluginsItem = Item("Open Plugins Folder", "", () => OpenPluginsFolderRequested?.Invoke());
        var logItem = Item("Open Log File", "", () => OpenLogRequested?.Invoke());

        _startupMenuItem = new ToolStripMenuItem("Start with Windows")
        {
            CheckOnClick = true,
            Checked = startWithWindows
        };
        _startupMenuItem.CheckedChanged += (_, _) =>
        {
            if (!_suppressStartupEvent)
                StartWithWindowsToggled?.Invoke(_startupMenuItem.Checked);
        };

        var exitItem = Item("Exit SliceRing", "", () => ExitRequested?.Invoke());

        _menu.Items.Add(settingsItem);
        _menu.Items.Add(previewItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(pluginsItem);
        _menu.Items.Add(logItem);
        _menu.Items.Add(_startupMenuItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(exitItem);

        _notifyIcon.ContextMenuStrip = _menu;
        _notifyIcon.DoubleClick += (_, _) => OpenSettingsRequested?.Invoke();
        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                OpenSettingsRequested?.Invoke();
        };
    }

    public void UpdateStartupChecked(bool isChecked)
    {
        if (_startupMenuItem.Checked == isChecked) return;
        _suppressStartupEvent = true;
        try
        {
            _startupMenuItem.Checked = isChecked;
        }
        finally
        {
            _suppressStartupEvent = false;
        }
    }

    public void ShowBalloon(string title, string message, ToolTipIcon icon = ToolTipIcon.Info)
    {
        try
        {
            _notifyIcon.ShowBalloonTip(3000, title, message, icon);
        }
        catch (Exception ex)
        {
            AppLogger.Instance.Debug($"Tray balloon failed: {ex.Message}");
        }
    }

    private static ToolStripMenuItem Item(string text, string glyph, Action onClick) =>
        new(text, GlyphImage(glyph, MenuText), (_, _) => onClick()) { ImageScaling = ToolStripItemImageScaling.None };

    /// <summary>Renders an icon-font glyph to a small bitmap for a menu item (Segoe Fluent Icons, else Segoe MDL2 Assets).</summary>
    private static Image? GlyphImage(string glyph, Color color)
    {
        try
        {
            Font font;
            try { font = new Font("Segoe Fluent Icons", 11f, GraphicsUnit.Point); }
            catch { font = new Font("Segoe MDL2 Assets", 11f, GraphicsUnit.Point); }

            using (font)
            {
                var bmp = new Bitmap(20, 20);
                using var g = Graphics.FromImage(bmp);
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                using var brush = new SolidBrush(color);
                using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(glyph, font, brush, new RectangleF(0, 0, 20, 20), fmt);
                return bmp;
            }
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// The ring-motif icon embedded in the exe, loaded at the display's small-icon size so it stays crisp at any DPI.
    /// </summary>
    private static Icon LoadTrayIcon()
    {
        try
        {
            using var stream = typeof(TrayController).Assembly.GetManifestResourceStream("SliceRing.ico");
            if (stream != null)
                return new Icon(stream, SystemInformation.SmallIconSize);
        }
        catch (Exception ex)
        {
            AppLogger.Instance.Debug($"Tray icon load failed: {ex.Message}");
        }
        return (Icon)SystemIcons.Application.Clone();
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();
        _trayIcon.Dispose();
    }

    private sealed class DarkMenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => MenuBack;
        public override Color ImageMarginGradientBegin => MenuBack;
        public override Color ImageMarginGradientMiddle => MenuBack;
        public override Color ImageMarginGradientEnd => MenuBack;
        public override Color MenuBorder => TrayController.MenuBorder;
        public override Color MenuItemBorder => MenuHover;
        public override Color MenuItemSelected => MenuHover;
        public override Color MenuItemSelectedGradientBegin => MenuHover;
        public override Color MenuItemSelectedGradientEnd => MenuHover;
        public override Color MenuItemPressedGradientBegin => MenuHover;
        public override Color MenuItemPressedGradientMiddle => MenuHover;
        public override Color MenuItemPressedGradientEnd => MenuHover;
        public override Color SeparatorDark => MenuSeparator;
        public override Color SeparatorLight => MenuBack;
        public override Color CheckBackground => Color.FromArgb(0x1B, 0x3A, 0x38);
        public override Color CheckSelectedBackground => Color.FromArgb(0x1B, 0x3A, 0x38);
        public override Color CheckPressedBackground => Color.FromArgb(0x1B, 0x3A, 0x38);
        public override Color ButtonSelectedBorder => MenuAccent;
    }

    private sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkMenuColors()) => RoundedEdges = false;

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? MenuText : MenuMuted;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            // Draw our own accent-coloured tick so the check is visible on the dark menu.
            var rect = new Rectangle(e.ImageRectangle.Location, e.ImageRectangle.Size);
            using var back = new SolidBrush(Color.FromArgb(0x1B, 0x3A, 0x38));
            e.Graphics.FillRectangle(back, rect);
            using var pen = new Pen(MenuAccent, 2f) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round };
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int cx = rect.X + rect.Width / 2, cy = rect.Y + rect.Height / 2;
            e.Graphics.DrawLines(pen, new[] { new Point(cx - 4, cy), new Point(cx - 1, cy + 3), new Point(cx + 4, cy - 3) });
        }
    }
}
