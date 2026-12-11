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

        int pad = S(26);
        int centerY = Height / 2;
        int dotRadius = S(11);
        int dotX = pad + dotRadius;
        int dotY = centerY - S(5);

        // Soft glow around the status dot.
        using (var glow1 = new SolidBrush(Color.FromArgb(26, color)))
        using (var glow2 = new SolidBrush(Color.FromArgb(46, color)))
        {
            int r1 = S(25);
            int r2 = S(18);
            g.FillEllipse(glow1, dotX - r1, dotY - r1, r1 * 2, r1 * 2);
            g.FillEllipse(glow2, dotX - r2, dotY - r2, r2 * 2, r2 * 2);
        }

        using (var fill = new SolidBrush(color))
        using (var ring = new Pen(Color.FromArgb(190, Color.White), Math.Max(1f, S(1))))
        {
            g.FillEllipse(fill, dotX - dotRadius, dotY - dotRadius, dotRadius * 2, dotRadius * 2);
            g.DrawEllipse(ring, dotX - dotRadius + S(3), dotY - dotRadius + S(3), dotRadius * 2 - S(6), dotRadius * 2 - S(6));
        }

        int textX = dotX + S(30);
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

        var statusSize = g.MeasureString(statusText, UiTheme.FontHuge);
        float statusY = centerY - statusSize.Height + S(2);
        g.DrawString(statusText, UiTheme.FontHuge, UiTheme.Brush(color), textX, statusY);
        g.DrawString(detail, UiTheme.FontMuted, UiTheme.Brush(UiTheme.Muted),
            new RectangleF(textX, centerY + S(5), Width - textX - pad, S(22)));

        // Right-hand session summary.
        if (_stats is not null)
        {
            var upper = $"Uptime today {_stats.UptimePercent:0.0}%";
            var avg = _stats.AverageLatency is double a ? $"avg {a:0} ms" : "avg \u2014";
            string checks = _stats.ChecksToday == 1 ? "1 check" : $"{_stats.ChecksToday:N0} checks";
            var lower = $"{checks} \u00b7 {avg} \u00b7 every {_intervalSeconds} s";

            var format = new StringFormat { Alignment = StringAlignment.Far };
            g.DrawString(upper, UiTheme.FontValueSmall, UiTheme.Brush(UiTheme.Text),
                new RectangleF(Width / 2f, centerY - S(29), Width / 2f - pad, S(22)), format);
            g.DrawString(lower, UiTheme.FontMuted, UiTheme.Brush(UiTheme.Muted),
                new RectangleF(Width / 2f, centerY + S(5), Width / 2f - pad, S(20)), format);

            if (_stats.OfflineToday > 0)
            {
                var offline = $"{_stats.OfflineToday:N0} offline";
                g.DrawString(offline, UiTheme.FontTiny, UiTheme.Brush(UiTheme.Red),
                    new RectangleF(Width / 2f, centerY + S(24), Width / 2f - pad, S(18)), format);
            }
        }
    }
}
