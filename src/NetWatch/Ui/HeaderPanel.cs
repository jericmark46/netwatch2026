using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace NetWatch;

internal sealed class HeaderPanel : RoundedPanel
{
    private CheckResult? _result;
    private SessionStats? _stats;
    private bool _paused;
    private int _intervalSeconds = 30;

    public HeaderPanel()
    {
        Height = 100;
        FillColor = UiTheme.Surface;
    }

    public void SetState(CheckResult? result, SessionStats stats, bool paused, int intervalSeconds)
    {
        _result = result;
        _stats = stats;
        _paused = paused;
        _intervalSeconds = intervalSeconds;
        Invalidate();
    }

    private int S(int value) => (int)Math.Round(value * DeviceDpi / 96.0);

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        var status = _result?.Status ?? LinkStatus.Unknown;
        var color = _paused ? UiTheme.Amber : UiTheme.StatusColor(status);
        string statusText = _paused ? "PAUSED" : UiTheme.StatusText(status);

        int pad = S(24);
        int textX = pad + S(34);
        int labelY = S(12);
        int statusY = S(25);

        // Small section label.
        g.DrawString("NETWORK STATUS", UiTheme.FontTitle, UiTheme.Brush(UiTheme.Dim),
            new RectangleF(textX, labelY, Width / 2f, S(14)));

        var statusSize = g.MeasureString(statusText, UiTheme.FontHuge);
        g.DrawString(statusText, UiTheme.FontHuge, UiTheme.Brush(color), textX, statusY);

        string latency = _result?.LatencyMs is double ms ? $" \u00b7 {ms:0} ms" : "";
        string detail;
        if (_paused)
        {
            detail = _result is null
                ? "Monitoring paused"
                : $"Monitoring paused \u00b7 last check {_result.Timestamp:HH:mm:ss}";
        }
        else if (_result is null)
        {
            detail = "Waiting for the first connectivity check\u2026";
        }
        else
        {
            detail = $"{_result.StatusDetail}{latency} \u00b7 last check {_result.Timestamp:HH:mm:ss}";
            if (_result.Network.VpnActive)
                detail += " \u00b7 VPN connected";
        }

        g.DrawString(detail, UiTheme.FontMuted, UiTheme.Brush(UiTheme.Muted),
            new RectangleF(textX, statusY + statusSize.Height + S(1),
                Math.Max(80, Width * 0.48f - textX), S(22)));

        // Status dot, centered against the large status text.
        int dotRadius = S(10);
        int dotX = pad + dotRadius;
        int dotY = (int)(statusY + statusSize.Height / 2) - dotRadius;

        using (var glow1 = new SolidBrush(Color.FromArgb(22, color)))
        using (var glow2 = new SolidBrush(Color.FromArgb(44, color)))
        {
            int r1 = S(23);
            int r2 = S(16);
            g.FillEllipse(glow1, dotX - r1, dotY - r1, r1 * 2, r1 * 2);
            g.FillEllipse(glow2, dotX - r2, dotY - r2, r2 * 2, r2 * 2);
        }

        using (var fill = new SolidBrush(color))
        using (var ring = new Pen(Color.FromArgb(190, Color.White), Math.Max(1f, S(1))))
        {
            g.FillEllipse(fill, dotX - dotRadius, dotY - dotRadius, dotRadius * 2, dotRadius * 2);
            g.DrawEllipse(ring, dotX - dotRadius + S(3), dotY - dotRadius + S(3),
                dotRadius * 2 - S(6), dotRadius * 2 - S(6));
        }

        // Right-hand session telemetry.
        if (_stats is not null)
        {
            int rightStart = (int)(Width * 0.56f);
            using (var separator = new Pen(UiTheme.BorderSoft))
                g.DrawLine(separator, rightStart - S(16), S(18), rightStart - S(16), Height - S(18));

            int areaX = rightStart;
            int areaWidth = Width - rightStart - pad;
            int gap = S(16);
            int colWidth = Math.Max(S(48), (areaWidth - gap * 2) / 3);

            var format = new StringFormat
            {
                Alignment = StringAlignment.Near,
                Trimming = StringTrimming.EllipsisCharacter,
                FormatFlags = StringFormatFlags.NoWrap,
            };

            void Stat(int column, string label, string value, Color? valueColor = null)
            {
                float x = areaX + column * (colWidth + gap);
                g.DrawString(label, UiTheme.FontTitle, UiTheme.Brush(UiTheme.Dim),
                    new RectangleF(x, S(22), colWidth, S(14)), format);
                g.DrawString(value, UiTheme.FontValueSmall, UiTheme.Brush(valueColor ?? UiTheme.Text),
                    new RectangleF(x, S(37), colWidth, S(20)), format);
            }

            var avg = _stats.AverageLatency is double a ? $"{a:0} ms" : "\u2014";
            string checks = _stats.ChecksToday.ToString("N0");
            Stat(0, "UPTIME", $"{_stats.UptimePercent:0.0}%",
                _stats.UptimePercent >= 99 ? UiTheme.Green : _stats.UptimePercent >= 90 ? UiTheme.Amber : UiTheme.Red);
            Stat(1, "CHECKS", checks);
            Stat(2, "AVG LATENCY", avg,
                _stats.AverageLatency is double average ? UiTheme.LatencyColor(average) : UiTheme.Dim);

            string footer = _stats.OfflineToday > 0
                ? $"{_stats.OfflineToday:N0} offline \u00b7 every {_intervalSeconds} s"
                : $"every {_intervalSeconds} s \u00b7 monitoring live";
            g.DrawString(footer, UiTheme.FontTiny,
                UiTheme.Brush(_stats.OfflineToday > 0 ? UiTheme.Red : UiTheme.Dim),
                new RectangleF(areaX, S(66), areaWidth, S(16)), format);
        }
    }
}
