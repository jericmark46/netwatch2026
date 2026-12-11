using System.Drawing.Drawing2D;
using System.Reflection;

namespace NetWatch;

internal static class TrayIconFactory
{
    private static readonly Dictionary<string, Icon> Cache = new();
    private static readonly object Gate = new();

    public static Icon GetStatusIcon(LinkStatus status, bool paused)
    {
        string key = paused ? "paused" : status.ToString();
        lock (Gate)
        {
            if (Cache.TryGetValue(key, out var cached))
                return cached;

            var icon = CreateIcon(paused ? UiTheme.Amber : UiTheme.StatusColor(status), paused);
            Cache[key] = icon;
            return icon;
        }
    }

    public static Icon LoadAppIcon()
    {
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("NetWatch.app.ico");
            if (stream is not null)
            {
                using var icon = new Icon(stream);
                return (Icon)icon.Clone();
            }
        }
        catch
        {
            // Fall back to a generated icon.
        }

        return GetStatusIcon(LinkStatus.Online, paused: false);
    }

    private static Icon CreateIcon(Color color, bool paused)
    {
        using var bitmap = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using (var glow = new SolidBrush(Color.FromArgb(55, color)))
            g.FillEllipse(glow, 1, 1, 30, 30);

        using (var fill = new SolidBrush(color))
            g.FillEllipse(fill, 5, 5, 22, 22);

        using (var ring = new Pen(Color.FromArgb(120, Color.White), 1.2f))
            g.DrawEllipse(ring, 5.5f, 5.5f, 21f, 21f);

        if (paused)
        {
            using var white = new SolidBrush(Color.FromArgb(240, Color.White));
            g.FillRectangle(white, 11.5f, 10, 3.2f, 12);
            g.FillRectangle(white, 17.3f, 10, 3.2f, 12);
        }
        else
        {
            using var pen = new Pen(Color.FromArgb(235, Color.White), 1.8f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
            };

            g.DrawArc(pen, 12, 11, 8, 8, 215, 110);
            g.DrawArc(pen, 9, 8, 14, 14, 215, 110);
            g.DrawArc(pen, 6.5f, 5.5f, 19, 19, 215, 110);

            using var dot = new SolidBrush(Color.FromArgb(245, Color.White));
            g.FillEllipse(dot, 14.4f, 18.4f, 3.2f, 3.2f);
        }

        var handle = bitmap.GetHicon();
        using var temp = Icon.FromHandle(handle);
        return (Icon)temp.Clone();
    }
}
