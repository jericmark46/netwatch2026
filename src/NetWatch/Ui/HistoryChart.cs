using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace NetWatch;

internal sealed class HistoryChart : Control
{
    private List<CheckPoint> _points = new();
    private int _maxPoints = 120;
    private int _hoverIndex = -1;
    private int _hoverX;
    private int _hoverY;

    public HistoryChart()
    {
        SetStyle(ControlStyles.UserPaint |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        BackColor = UiTheme.Surface;
        Font = UiTheme.FontSmall;
        Cursor = Cursors.Cross;
    }

    public void SetData(IEnumerable<CheckPoint> points, int maxPoints)
    {
        _points = points.ToList();
        _maxPoints = Math.Clamp(maxPoints, 10, 600);
        if (_hoverIndex >= _points.Count) _hoverIndex = -1;
        Invalidate();
    }

    private int S(int value) => (int)Math.Round(value * DeviceDpi / 96.0);

    private RectangleF PlotRect()
    {
        int left = S(58);
        int top = S(8);
        int right = Math.Max(left + 20, Width - S(10));
        int bottom = Math.Max(top + 20, Height - S(30));
        return new RectangleF(left, top, right - left, bottom - top);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.Clear(BackColor);

        var plot = PlotRect();
        if (plot.Width < 20 || plot.Height < 20) return;

        if (_points.Count == 0)
        {
            var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("No checks recorded yet", UiTheme.FontMuted, UiTheme.Brush(UiTheme.Dim), plot, format);
            return;
        }

        double maxLatency = _points
            .Where(p => p.LatencyMs.HasValue)
            .Select(p => p.LatencyMs!.Value)
            .DefaultIfEmpty(0)
            .Max();
        double yMax = NiceMax(maxLatency);

        // Latency quality bands: green <= 90 ms, amber 91-120 ms, red above.
        void FillBand(double fromMs, double toMs, Color color, int alpha)
        {
            float yTop = plot.Bottom - (float)Math.Clamp(toMs / yMax, 0, 1) * plot.Height;
            float yBottom = plot.Bottom - (float)Math.Clamp(fromMs / yMax, 0, 1) * plot.Height;
            if (yBottom - yTop < 0.5f) return;
            using var brush = new SolidBrush(Color.FromArgb(alpha, color));
            g.FillRectangle(brush, plot.Left, yTop, plot.Width, yBottom - yTop);
        }

        FillBand(0, 90, UiTheme.Green, 14);
        FillBand(90, 120, UiTheme.Amber, 18);
        FillBand(120, yMax, UiTheme.Red, 14);

        using (var gridPen = new Pen(UiTheme.Border))
        {
            for (int i = 0; i <= 2; i++)
            {
                float y = plot.Bottom - (float)(plot.Height * (i / 2.0));
                g.DrawLine(gridPen, plot.Left, y, plot.Right, y);

                string label = i switch
                {
                    0 => "0",
                    2 => $"{(int)yMax} ms",
                    _ => $"{(int)(yMax / 2)}",
                };
                var size = g.MeasureString(label, UiTheme.FontTiny);
                g.DrawString(label, UiTheme.FontTiny, UiTheme.Brush(UiTheme.Dim),
                    plot.Left - size.Width - S(7), y - size.Height / 2);
            }
        }

        // Dashed threshold markers at 90 ms and 120 ms.
        void ThresholdLine(double ms, Color color)
        {
            if (ms >= yMax) return;
            float y = plot.Bottom - (float)(ms / yMax) * plot.Height;
            using var pen = new Pen(Color.FromArgb(110, color)) { DashStyle = DashStyle.Dot };
            g.DrawLine(pen, plot.Left, y, plot.Right, y);
        }

        ThresholdLine(90, UiTheme.Amber);
        ThresholdLine(120, UiTheme.Red);

        int n = Math.Min(_points.Count, _maxPoints);
        int start = _points.Count - n;
        float step = plot.Width / Math.Max(1, n - 1);
        float PointX(int index) => plot.Right - (n - 1 - index) * step;

        // Colored status strip along the bottom.
        float stripY = plot.Bottom + S(3);
        for (int i = 0; i < n; i++)
        {
            var color = UiTheme.StatusColor(_points[start + i].Status);
            using var brush = new SolidBrush(color);
            g.FillRectangle(brush, PointX(i), stripY, Math.Max(2, step - 1), S(3));
        }

        // Latency line with soft fill, split across gaps and colored by latency band.
        var run = new List<PointF>();
        var runLatency = new List<double>();
        void FlushRun()
        {
            if (run.Count == 0) return;

            if (run.Count > 1)
            {
                float thickness = Math.Max(1.4f, (float)S(2));
                for (int i = 1; i < run.Count; i++)
                {
                    double worst = Math.Max(runLatency[i - 1], runLatency[i]);
                    var color = UiTheme.LatencyColor(worst);

                    using (var fillBrush = new SolidBrush(Color.FromArgb(38, color)))
                    {
                        g.FillPolygon(fillBrush, new[]
                        {
                            run[i - 1],
                            run[i],
                            new PointF(run[i].X, plot.Bottom),
                            new PointF(run[i - 1].X, plot.Bottom),
                        });
                    }

                    using var linePen = new Pen(Color.FromArgb(225, color), thickness);
                    g.DrawLine(linePen, run[i - 1], run[i]);
                }
            }

            run.Clear();
            runLatency.Clear();
        }

        for (int i = 0; i < n; i++)
        {
            var point = _points[start + i];
            if (point.LatencyMs is double latency)
            {
                float normalized = (float)Math.Clamp(latency / yMax, 0, 1);
                float y = plot.Bottom - normalized * plot.Height;
                run.Add(new PointF(PointX(i), y));
                runLatency.Add(latency);
            }
            else
            {
                FlushRun();
            }
        }
        FlushRun();

        // Dots: latency band when a measurement exists, connectivity state otherwise.
        for (int i = 0; i < n; i++)
        {
            var point = _points[start + i];
            float x = PointX(i);
            float y = point.LatencyMs is double latency
                ? plot.Bottom - (float)Math.Clamp(latency / yMax, 0, 1) * plot.Height
                : plot.Bottom;

            var color = point.LatencyMs is double ms
                ? UiTheme.LatencyColor(ms)
                : UiTheme.StatusColor(point.Status);
            using var dot = new SolidBrush(color);
            g.FillEllipse(dot, x - S(3), y - S(3), S(6), S(6));
        }

        // Hover crosshair.
        if (_hoverIndex >= start && _hoverIndex < _points.Count)
        {
            var point = _points[_hoverIndex];
            float x = PointX(_hoverIndex - start);

            using var pen = new Pen(Color.FromArgb(100, UiTheme.Muted)) { DashStyle = DashStyle.Dash };
            g.DrawLine(pen, x, plot.Top, x, plot.Bottom);

            string text = $"{point.Time:HH:mm:ss} \u00b7 {UiTheme.StatusText(point.Status)}" +
                          (point.LatencyMs is double ms ? $" \u00b7 {ms:0} ms" : "");
            var size = g.MeasureString(text, UiTheme.FontTiny);
            float boxWidth = size.Width + S(14);
            float boxHeight = size.Height + S(8);
            float boxX = Math.Clamp(x - boxWidth / 2, plot.Left, plot.Right - boxWidth);
            float boxY = Math.Max(plot.Top, _hoverY - boxHeight - S(10));

            using var boxPath = UiTheme.RoundedRect(new RectangleF(boxX, boxY, boxWidth, boxHeight), S(5));
            using var boxBrush = new SolidBrush(Color.FromArgb(240, UiTheme.SurfaceAlt));
            using var boxPen = new Pen(UiTheme.Border);
            g.FillPath(boxBrush, boxPath);
            g.DrawPath(boxPen, boxPath);
            g.DrawString(text, UiTheme.FontTiny, UiTheme.Brush(UiTheme.Text), boxX + S(7), boxY + S(4));
        }

        // Time labels for the visible window.
        var first = _points[start].Time;
        var last = _points[^1].Time;
        var firstSize = g.MeasureString(first.ToString("HH:mm"), UiTheme.FontTiny);
        g.DrawString(first.ToString("HH:mm"), UiTheme.FontTiny, UiTheme.Brush(UiTheme.Dim), plot.Left, plot.Bottom + S(10));
        g.DrawString(last.ToString("HH:mm"), UiTheme.FontTiny, UiTheme.Brush(UiTheme.Dim),
            plot.Right - firstSize.Width, plot.Bottom + S(10));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        if (_points.Count == 0) return;

        var plot = PlotRect();
        int n = Math.Min(_points.Count, _maxPoints);
        int start = _points.Count - n;
        float step = plot.Width / Math.Max(1, n - 1);

        int index = (int)Math.Round((e.X - plot.Right + (n - 1) * step) / step) + start;
        index = Math.Clamp(index, start, _points.Count - 1);

        _hoverX = e.X;
        _hoverY = e.Y;
        if (index != _hoverIndex)
        {
            _hoverIndex = index;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hoverIndex = -1;
        Invalidate();
    }

    private static double NiceMax(double value)
    {
        // Scale tightly to the recorded peak so the plot uses its full height
        // (500 ms data tops out at 500 ms, not the next arbitrary gridline).
        value = Math.Max(10, value);
        double step = value switch
        {
            <= 100 => 10,
            <= 300 => 25,
            <= 600 => 50,
            <= 1200 => 100,
            <= 3000 => 250,
            _ => 500,
        };
        return Math.Ceiling(value / step) * step;
    }
}
