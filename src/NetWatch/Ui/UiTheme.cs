using System.Drawing.Drawing2D;

namespace NetWatch;

internal static class UiTheme
{
    public static readonly Color Bg = Color.FromArgb(10, 14, 19);
    public static readonly Color Surface = Color.FromArgb(19, 26, 34);
    public static readonly Color SurfaceAlt = Color.FromArgb(25, 34, 44);
    public static readonly Color Border = Color.FromArgb(41, 53, 66);
    public static readonly Color Text = Color.FromArgb(230, 237, 243);
    public static readonly Color Muted = Color.FromArgb(143, 155, 170);
    public static readonly Color Dim = Color.FromArgb(100, 112, 127);
    public static readonly Color Green = Color.FromArgb(63, 185, 80);
    public static readonly Color Amber = Color.FromArgb(210, 153, 34);
    public static readonly Color Red = Color.FromArgb(248, 81, 73);
    public static readonly Color Blue = Color.FromArgb(88, 166, 255);
    public static readonly Color Gray = Color.FromArgb(125, 133, 144);

    public static readonly Font FontBody = new("Segoe UI", 9f);
    public static readonly Font FontSmall = new("Segoe UI", 8.25f);
    public static readonly Font FontTiny = new("Segoe UI", 7.75f);
    public static readonly Font FontTitle = new("Segoe UI Semibold", 8f);
    public static readonly Font FontValue = new("Segoe UI Semibold", 12.5f);
    public static readonly Font FontValueSmall = new("Segoe UI Semibold", 10.5f);
    public static readonly Font FontValueIp = new("Segoe UI Semibold", 9.5f);
    public static readonly Font FontHuge = new("Segoe UI Semibold", 21f);
    public static readonly Font FontMuted = new("Segoe UI", 8.75f);
    public static readonly Font FontMono = new("Consolas", 8.25f);

    private static readonly Dictionary<Color, SolidBrush> BrushCache = new();

    public static SolidBrush Brush(Color color)
    {
        if (!BrushCache.TryGetValue(color, out var brush))
        {
            brush = new SolidBrush(color);
            BrushCache[color] = brush;
        }
        return brush;
    }

    /// <summary>Latency bands: good (green) up to 90 ms, watch (amber) up to 120 ms, slow (red) above.</summary>
    public static Color LatencyColor(double latencyMs) =>
        latencyMs <= 90 ? Green : latencyMs <= 120 ? Amber : Red;

    public static Color StatusColor(LinkStatus status) => status switch
    {
        LinkStatus.Online => Green,
        LinkStatus.Limited => Amber,
        LinkStatus.Offline => Red,
        LinkStatus.Checking => Blue,
        _ => Gray,
    };

    public static string StatusText(LinkStatus status) => status switch
    {
        LinkStatus.Online => "ONLINE",
        LinkStatus.Limited => "LIMITED",
        LinkStatus.Offline => "OFFLINE",
        LinkStatus.Checking => "CHECKING",
        _ => "STARTING",
    };

    public static GraphicsPath RoundedRect(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        radius = Math.Max(0f, Math.Min(radius, Math.Min(rect.Width, rect.Height) / 2f));
        float d = radius * 2f;
        if (d <= 0.1f)
        {
            path.AddRectangle(rect);
            path.CloseFigure();
            return path;
        }

        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
