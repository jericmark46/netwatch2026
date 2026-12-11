using System.Drawing.Drawing2D;

namespace NetWatch;

internal sealed class TechButton : Button
{
    private bool _hover;
    private bool _pressed;

    public bool Accent { get; set; }

    public TechButton()
    {
        SetStyle(ControlStyles.UserPaint |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        BackColor = UiTheme.SurfaceAlt;
        ForeColor = UiTheme.Text;
        Font = UiTheme.FontBody;
        Cursor = Cursors.Hand;
        Height = 30;
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        _pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs mevent)
    {
        _pressed = true;
        Invalidate();
        base.OnMouseDown(mevent);
    }

    protected override void OnMouseUp(MouseEventArgs mevent)
    {
        _pressed = false;
        Invalidate();
        base.OnMouseUp(mevent);
    }

    private int S(double value) => (int)Math.Round(value * DeviceDpi / 96.0);

    protected override void OnPaint(PaintEventArgs pevent)
    {
        var g = pevent.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? UiTheme.Bg);

        Color fill, border, text;
        if (Accent)
        {
            fill = _pressed
                ? UiTheme.Blend(UiTheme.Accent, Color.Black, 0.2)
                : _hover ? UiTheme.Blend(UiTheme.Accent, Color.White, 0.15) : UiTheme.Accent;
            border = UiTheme.Blend(fill, Color.Black, 0.15);
            text = UiTheme.Bg;
        }
        else
        {
            fill = _pressed ? UiTheme.Surface : _hover ? UiTheme.SurfaceHover : UiTheme.SurfaceAlt;
            border = _hover ? UiTheme.AccentSoft : UiTheme.Border;
            text = Enabled ? UiTheme.Text : UiTheme.Dim;
        }

        var rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
        using var path = UiTheme.RoundedRect(rect, 6f);
        using (var brush = new SolidBrush(fill))
            g.FillPath(brush, path);
        using (var pen = new Pen(border))
            g.DrawPath(pen, path);

        var textRect = new Rectangle(S(2), 0, Width - S(4), Height);
        TextRenderer.DrawText(g, Text, Font, textRect, text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}
