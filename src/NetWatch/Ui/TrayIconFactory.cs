using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace NetWatch;

internal static class TrayIconFactory
{
    // Windows picks the frame that matches the notification-area small icon
    // metric. Supplying only a 32x32 frame makes the shell stretch it, which
    // looks oversized next to the tray chevron on a 100% display.
    private static readonly int[] IconSizes = { 16, 20, 24, 32 };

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
        var frames = new byte[IconSizes.Length][];
        for (int i = 0; i < IconSizes.Length; i++)
            frames[i] = RenderFrame(IconSizes[i], color, paused);

        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write((ushort)0); // reserved
            writer.Write((ushort)1); // icon
            writer.Write((ushort)IconSizes.Length);

            int offset = 6 + 16 * IconSizes.Length;
            for (int i = 0; i < IconSizes.Length; i++)
            {
                int size = IconSizes[i];
                writer.Write((byte)(size >= 256 ? 0 : size));
                writer.Write((byte)(size >= 256 ? 0 : size));
                writer.Write((byte)0); // palette colours
                writer.Write((byte)0); // reserved
                writer.Write((ushort)1); // planes
                writer.Write((ushort)32); // bits per pixel
                writer.Write(frames[i].Length);
                writer.Write(offset);
                offset += frames[i].Length;
            }

            foreach (var frame in frames)
                writer.Write(frame);
        }

        stream.Position = 0;
        return new Icon(stream);
    }

    private static Bitmap RenderIcon(int size, Color color, bool paused)
    {
        var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);

        // Draw in a fixed 32x32 coordinate space and scale to the target frame
        // so every size keeps the same optical weight.
        g.ScaleTransform(size / 32f, size / 32f);

        using (var glow = new SolidBrush(Color.FromArgb(55, color)))
            g.FillEllipse(glow, 2.5f, 2.5f, 27f, 27f);

        using (var fill = new SolidBrush(color))
            g.FillEllipse(fill, 5f, 5f, 22f, 22f);

        using (var ring = new Pen(Color.FromArgb(120, Color.White), 1.2f))
            g.DrawEllipse(ring, 5.5f, 5.5f, 21f, 21f);

        if (paused)
        {
            using var white = new SolidBrush(Color.FromArgb(240, Color.White));
            g.FillRectangle(white, 11.5f, 10f, 3.2f, 12f);
            g.FillRectangle(white, 17.3f, 10f, 3.2f, 12f);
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

        return bitmap;
    }

    private static byte[] RenderFrame(int size, Color color, bool paused)
    {
        using var bitmap = RenderIcon(size, color, paused);
        return EncodeDibFrame(bitmap);
    }

    /// <summary>Encode a bitmap as a 32bpp icon frame (DIB + empty AND mask).</summary>
    private static byte[] EncodeDibFrame(Bitmap bitmap)
    {
        int size = bitmap.Width;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);

        // BITMAPINFOHEADER; height is doubled because the icon stores the XOR
        // image followed by the legacy AND mask.
        writer.Write(40);
        writer.Write(size);
        writer.Write(size * 2);
        writer.Write((ushort)1);
        writer.Write((ushort)32);
        writer.Write(0); // BI_RGB
        writer.Write(size * size * 4);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);

        var data = bitmap.LockBits(
            new Rectangle(0, 0, size, size),
            ImageLockMode.ReadOnly,
            PixelFormat.Format32bppArgb);
        try
        {
            int stride = data.Stride;
            int absStride = Math.Abs(stride);
            var row = new byte[size * 4];
            // Icon DIBs are stored bottom-up.
            for (int i = 0; i < size; i++)
            {
                int sourceRow = stride > 0 ? size - 1 - i : i;
                Marshal.Copy(IntPtr.Add(data.Scan0, sourceRow * absStride), row, 0, row.Length);
                writer.Write(row);
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        int maskStride = ((size + 31) / 32) * 4;
        var maskRow = new byte[maskStride];
        for (int y = 0; y < size; y++)
            writer.Write(maskRow);

        writer.Flush();
        return stream.ToArray();
    }
}
