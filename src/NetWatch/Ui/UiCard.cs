using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace NetWatch;

internal sealed class UiCard : RoundedPanel
{
    private static readonly StringFormat RowFormat = new(StringFormatFlags.NoWrap)
    {
        Trimming = StringTrimming.EllipsisCharacter,
    };

    private static readonly StringFormat ValueFormat = new(StringFormatFlags.NoWrap)
    {
        Trimming = StringTrimming.EllipsisCharacter,
    };

    private string _title = "";
    private string? _value;
    private string? _sub;
    private Color? _valueColor;
    private Font _valueFont = UiTheme.FontValue;

    public string Title
    {
        get => _title;
        set { _title = value; Invalidate(); }
    }

    public string? Value
    {
        get => _value;
        set { _value = value; Invalidate(); }
    }

    public string? Sub
    {
        get => _sub;
        set { _sub = value; Invalidate(); }
    }

    public Color? ValueColor
    {
        get => _valueColor;
        set { _valueColor = value; Invalidate(); }
    }

    public Font ValueFont
    {
        get => _valueFont;
        set { _valueFont = value; Invalidate(); }
    }

    /// <summary>Draw the main value on a single line, ellipsizing long text (for IP addresses).</summary>
    public bool SingleLineValue { get; set; }

    public List<(string Label, string Value)> Rows { get; } = new();

    private int S(int value) => (int)Math.Round(value * DeviceDpi / 96.0);

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        int padX = S(15);
        int padTop = S(12);
        int width = Width - padX * 2;
        if (width <= 10) return;

        int y = padTop;
        g.DrawString(Title.ToUpperInvariant(), UiTheme.FontTitle, UiTheme.Brush(UiTheme.Muted),
            new RectangleF(padX, y, width, S(16)));
        y += S(20);

        if (!string.IsNullOrWhiteSpace(Value))
        {
            var valueColor = ValueColor ?? UiTheme.Text;
            var measured = g.MeasureString(Value, ValueFont, width);
            float valueHeight = Math.Min(measured.Height, S(38));
            g.DrawString(Value, ValueFont, UiTheme.Brush(valueColor),
                new RectangleF(padX, y, width, valueHeight),
                SingleLineValue ? ValueFormat : null);
            y += (int)Math.Ceiling(valueHeight) + S(1);
        }

        if (!string.IsNullOrWhiteSpace(Sub))
        {
            var measured = g.MeasureString(Sub, UiTheme.FontTiny, width);
            float subHeight = Math.Min(measured.Height, S(30));
            g.DrawString(Sub, UiTheme.FontTiny, UiTheme.Brush(UiTheme.Dim),
                new RectangleF(padX, y, width, subHeight));
            y += (int)Math.Ceiling(subHeight) + S(2);
        }

        if (Rows.Count == 0) return;

        int labelWidth = Math.Min(S(82), width / 3);
        int valueWidth = width - labelWidth;
        int available = Height - y - S(12);
        if (available <= 0) return;

        // Reserve a pixel per row so the last row is never clipped by the card edge.
        float rowHeight = Math.Min(S(23), Math.Max(S(13), (available - Rows.Count) / (float)Rows.Count));

        foreach (var (label, value) in Rows)
        {
            g.DrawString(label, UiTheme.FontSmall, UiTheme.Brush(UiTheme.Dim),
                new RectangleF(padX, y + S(1), labelWidth, rowHeight));
            g.DrawString(string.IsNullOrWhiteSpace(value) ? "\u2014" : value,
                UiTheme.FontSmall, UiTheme.Brush(UiTheme.Text),
                new RectangleF(padX + labelWidth, y + S(1), valueWidth, rowHeight), RowFormat);

            y += (int)Math.Ceiling(rowHeight);
        }
    }
}
