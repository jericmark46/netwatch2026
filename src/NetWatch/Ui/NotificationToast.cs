using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace NetWatch;

/// <summary>
/// A single reusable desktop notification. Instead of stacking balloon tips, the
/// same panel is kept on screen and its text/colour are updated in place.
/// </summary>
internal sealed class NotificationToast : Form
{
    private const int VisibleMs = 7000;
    private const int ProgressIntervalMs = 50;

    private static NotificationToast? _instance;
    private static Icon? _appIcon;

    private readonly System.Windows.Forms.Timer _progressTimer = new();
    private string _title = "";
    private string _message = "";
    private Color _accent = UiTheme.Accent;
    private Action? _onClick;
    private int _remainingMs = VisibleMs;
    private Rectangle _closeBounds;
    private bool _closeHover;
    private bool _hover;
    private bool _shuttingDown;

    private NotificationToast()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = UiTheme.Surface;
        DoubleBuffered = true;
        Size = new Size(S(420), S(128));
        SetStyle(ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint |
                 ControlStyles.ResizeRedraw, true);

        _progressTimer.Interval = ProgressIntervalMs;
        _progressTimer.Tick += (_, _) =>
        {
            if (_hover) return;
            _remainingMs -= ProgressIntervalMs;
            if (_remainingMs <= 0)
            {
                HideToast();
                return;
            }
            Invalidate();
        };

        MouseEnter += (_, _) => { _hover = true; Invalidate(); };
        MouseLeave += (_, _) =>
        {
            _hover = false;
            _closeHover = false;
            Invalidate();
        };
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    private int CurrentDpi
    {
        get
        {
            if (IsHandleCreated)
            {
                try
                {
                    uint dpi = GetDpiForWindow(Handle);
                    if (dpi >= 48) return (int)dpi;
                }
                catch
                {
                    // Older Windows versions: fall back to the WinForms value.
                }
            }
            return DeviceDpi;
        }
    }

    private int S(double value) => (int)Math.Round(value * CurrentDpi / 96.0);

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
            cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW
            return cp;
        }
    }

    public static void ShowNotification(string title, string message, Color accent, Action? onClick = null)
    {
        var toast = _instance;
        if (toast is null || toast.IsDisposed)
        {
            toast = new NotificationToast();
            _instance = toast;
        }

        toast._title = title;
        toast._message = message;
        toast._accent = accent;
        toast._onClick = onClick;
        toast._remainingMs = VisibleMs;
        toast.Present();
    }

    public static void Shutdown()
    {
        var toast = _instance;
        _instance = null;
        if (toast is null) return;

        try
        {
            toast._shuttingDown = true;
            toast._progressTimer.Stop();
            toast.Close();
            toast.Dispose();
        }
        catch
        {
            // Application is already shutting down.
        }
    }

    private void Present()
    {
        _remainingMs = VisibleMs;
        _closeHover = false;

        bool wasVisible = Visible;
        if (!wasVisible)
            Show();

        // The constructor runs before the handle exists and therefore before the
        // monitor DPI is known; size again now that DeviceDpi is live so text is
        // never clipped on scaled displays.
        var target = new Size(S(420), S(128));
        if (Size != target) Size = target;

        PositionOnScreen();
        ApplyRoundedRegion();

        if (wasVisible)
            BringToFront();

        _progressTimer.Stop();
        _progressTimer.Start();
        Invalidate();
    }

    private void HideToast()
    {
        _progressTimer.Stop();
        Hide();
    }

    private void PositionOnScreen()
    {
        var area = Screen.PrimaryScreen?.WorkingArea ?? Screen.GetWorkingArea(Cursor.Position);
        Location = new Point(
            area.Right - Width - S(16),
            area.Bottom - Height - S(16));
    }

    private void ApplyRoundedRegion()
    {
        using var path = UiTheme.RoundedRect(new RectangleF(0, 0, Width, Height), S(10));
        var old = Region;
        Region = new Region(path);
        old?.Dispose();
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        Size = new Size(S(420), S(128));
        PositionOnScreen();
        ApplyRoundedRegion();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_shuttingDown)
        {
            e.Cancel = true;
            HideToast();
            return;
        }
        base.OnFormClosing(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        bool closeHover = _closeBounds.Contains(e.Location);
        if (closeHover != _closeHover)
        {
            _closeHover = closeHover;
            Invalidate();
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            if (_closeBounds.Contains(e.Location))
            {
                HideToast();
                return;
            }

            var action = _onClick;
            HideToast();
            action?.Invoke();
        }

        base.OnMouseClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        var bounds = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
        using (var path = UiTheme.RoundedRect(bounds, S(10)))
        using (var fill = new LinearGradientBrush(
                   bounds,
                   UiTheme.SurfaceAlt,
                   UiTheme.Blend(UiTheme.Surface, UiTheme.Bg, 0.55),
                   LinearGradientMode.Vertical))
        {
            g.FillPath(fill, path);
        }

        using (var border = new Pen(UiTheme.Blend(UiTheme.Border, _accent, 0.18)))
            using (var path = UiTheme.RoundedRect(bounds, S(10)))
                g.DrawPath(border, path);

        // Accent strip on the left edge.
        using (var accent = new SolidBrush(_accent))
        {
            using var strip = UiTheme.RoundedRect(
                new RectangleF(S(1), S(12), S(3), Height - S(24)), S(2));
            g.FillPath(accent, strip);
        }

        // App icon.
        _appIcon ??= TrayIconFactory.LoadAppIcon();
        var iconRect = new Rectangle(S(18), S(20), S(40), S(40));
        try { g.DrawIcon(_appIcon, iconRect); } catch { }

        int textX = S(72);
        int textWidth = Width - textX - S(22);

        TextRenderer.DrawText(g, "NETWATCH", UiTheme.FontTitle,
            new Rectangle(textX, S(13), textWidth, S(15)), _accent,
            TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

        TextRenderer.DrawText(g, _title, UiTheme.FontValueSmall,
            new Rectangle(textX, S(29), textWidth, S(22)), UiTheme.Text,
            TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis |
            TextFormatFlags.SingleLine);

        TextRenderer.DrawText(g, _message, UiTheme.FontSmall,
            new Rectangle(textX, S(55), textWidth, S(46)), UiTheme.Muted,
            TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak |
            TextFormatFlags.EndEllipsis);

        // Close control.
        _closeBounds = new Rectangle(Width - S(34), S(10), S(24), S(24));
        var crossColor = _closeHover ? UiTheme.Red : UiTheme.Dim;
        using (var pen = new Pen(crossColor, Math.Max(1f, S(1.4f))))
        {
            int cx = _closeBounds.Left + S(8);
            int cy = _closeBounds.Top + S(8);
            int size = S(8);
            g.DrawLine(pen, cx, cy, cx + size, cy + size);
            g.DrawLine(pen, cx + size, cy, cx, cy + size);
        }

        // Countdown line.
        float progress = Math.Clamp((float)_remainingMs / VisibleMs, 0f, 1f);
        if (progress > 0)
        {
            int lineY = Height - S(5);
            using var line = new Pen(Color.FromArgb(150, _accent), Math.Max(1f, S(2f)));
            g.DrawLine(line, S(12), lineY, S(12) + (Width - S(24)) * progress, lineY);
        }
    }
}
