using System.Drawing.Drawing2D;

namespace NetWatch;

internal class RoundedPanel : Panel
{
    public Color FillColor { get; set; } = UiTheme.Surface;
    public Color BorderColor { get; set; } = UiTheme.Border;
    public float Radius { get; set; } = 10f;

    public RoundedPanel()
    {
        SetStyle(ControlStyles.UserPaint |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        BackColor = UiTheme.Bg;
        Margin = new Padding(0);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);

        var rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
        using var path = UiTheme.RoundedRect(rect, Radius);
        using var fill = new SolidBrush(FillColor);
        g.FillPath(fill, path);
        using var border = new Pen(BorderColor);
        g.DrawPath(border, path);
    }
}
