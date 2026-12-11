using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace NetWatch;

internal sealed class ChartSection : RoundedPanel
{
    private string _title = "CONNECTIVITY HISTORY";
    private string _subtitle = "";

    public HistoryChart Chart { get; } = new();

    public string Title
    {
        get => _title;
        set { _title = value; Invalidate(); }
    }

    public string Subtitle
    {
        get => _subtitle;
        set { _subtitle = value; Invalidate(); }
    }

    public ChartSection()
    {
        FillColor = UiTheme.Surface;
        Chart.BackColor = UiTheme.Surface;
        Controls.Add(Chart);
        BackColor = UiTheme.Bg;
    }

    private int S(int value) => (int)Math.Round(value * DeviceDpi / 96.0);

    protected override void OnResize(EventArgs eventargs)
    {
        base.OnResize(eventargs);
        Chart.Bounds = new Rectangle(S(16), S(40), Math.Max(10, Width - S(32)), Math.Max(10, Height - S(56)));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        g.DrawString(Title, UiTheme.FontTitle, UiTheme.Brush(UiTheme.Muted),
            new RectangleF(S(16), S(14), Width - S(32), S(16)));

        if (!string.IsNullOrWhiteSpace(Subtitle))
        {
            var format = new StringFormat { Alignment = StringAlignment.Far };
            g.DrawString(Subtitle, UiTheme.FontTiny, UiTheme.Brush(UiTheme.Dim),
                new RectangleF(S(16), S(15), Width - S(32), S(16)), format);
        }
    }
}

internal sealed class EventsSection : RoundedPanel
{
    private string _title = "EVENT LOG";
    private string _subtitle = "today \u00b7 newest first";

    public EventListView List { get; } = new();

    public string Title
    {
        get => _title;
        set { _title = value; Invalidate(); }
    }

    public string Subtitle
    {
        get => _subtitle;
        set { _subtitle = value; Invalidate(); }
    }

    public EventsSection()
    {
        FillColor = UiTheme.Surface;
        List.BackColor = UiTheme.Surface;
        Controls.Add(List);
        BackColor = UiTheme.Bg;
    }

    private int S(int value) => (int)Math.Round(value * DeviceDpi / 96.0);

    protected override void OnResize(EventArgs eventargs)
    {
        base.OnResize(eventargs);
        List.Bounds = new Rectangle(S(14), S(40), Math.Max(10, Width - S(28)), Math.Max(10, Height - S(54)));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        g.DrawString(Title, UiTheme.FontTitle, UiTheme.Brush(UiTheme.Muted),
            new RectangleF(S(16), S(14), Width - S(32), S(16)));

        var format = new StringFormat { Alignment = StringAlignment.Far };
        g.DrawString(Subtitle, UiTheme.FontTiny, UiTheme.Brush(UiTheme.Dim),
            new RectangleF(S(16), S(15), Width - S(32), S(16)), format);
    }
}
