using System.Drawing.Drawing2D;

namespace NetWatch;

internal static class UiTheme
{
    // Deep navy/charcoal palette with a cyan accent for a technical console look.
    public static readonly Color Bg = Color.FromArgb(7, 11, 16);
    public static readonly Color Surface = Color.FromArgb(15, 23, 32);
    public static readonly Color SurfaceAlt = Color.FromArgb(19, 29, 40);
    public static readonly Color SurfaceHover = Color.FromArgb(27, 39, 52);
    public static readonly Color Border = Color.FromArgb(35, 50, 66);
    public static readonly Color BorderSoft = Color.FromArgb(26, 38, 51);
    public static readonly Color Text = Color.FromArgb(230, 237, 243);
    public static readonly Color Muted = Color.FromArgb(147, 164, 184);
    public static readonly Color Dim = Color.FromArgb(100, 116, 139);
    public static readonly Color Green = Color.FromArgb(63, 185, 80);
    public static readonly Color Amber = Color.FromArgb(210, 153, 34);
    public static readonly Color Red = Color.FromArgb(248, 81, 73);
    public static readonly Color Blue = Color.FromArgb(88, 166, 255);
    public static readonly Color Gray = Color.FromArgb(125, 133, 144);
    public static readonly Color Accent = Color.FromArgb(56, 189, 248);
    public static readonly Color AccentSoft = Color.FromArgb(14, 165, 233);

    private const string UiFamily = "Bahnschrift";
    private const string UiSemiBold = "Bahnschrift SemiBold";
    private const string UiLight = "Bahnschrift Light";
    private const string MonoFamily = "Consolas";

    // Bahnschrift is a technical DIN-style face shipped with Windows 10/11.
    public static readonly Font FontBody = new(UiFamily, 9.5f);
    public static readonly Font FontSmall = new(UiFamily, 8.75f);
    public static readonly Font FontTiny = new(UiLight, 8f);
    public static readonly Font FontTitle = new(UiSemiBold, 8.5f);
    public static readonly Font FontValue = new(UiSemiBold, 13.5f);
    public static readonly Font FontValueSmall = new(UiSemiBold, 11f);
    public static readonly Font FontValueIp = new(MonoFamily, 10f);
    public static readonly Font FontHuge = new(UiSemiBold, 22f);
    public static readonly Font FontMuted = new(UiFamily, 9f);
    public static readonly Font FontMono = new(MonoFamily, 8.75f);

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

    public static Color Blend(Color from, Color to, double amount)
    {
        amount = Math.Clamp(amount, 0, 1);
        return Color.FromArgb(
            (int)(from.R + (to.R - from.R) * amount),
            (int)(from.G + (to.G - from.G) * amount),
            (int)(from.B + (to.B - from.B) * amount));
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
