using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace NetWatch;

internal sealed class EventListView : ListView
{
    private static readonly Font HeaderFont = new("Segoe UI Semibold", 8f);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hWnd, string? subAppName, string? subIdList);

    public EventListView()
    {
        View = View.Details;
        FullRowSelect = true;
        HeaderStyle = ColumnHeaderStyle.Nonclickable;
        OwnerDraw = true;
        MultiSelect = false;
        HideSelection = true;
        GridLines = false;
        BorderStyle = BorderStyle.None;
        Scrollable = true;
        Font = UiTheme.FontSmall;
        BackColor = UiTheme.Surface;
        ForeColor = UiTheme.Text;
        Columns.Add("TIME", 68);
        Columns.Add("EVENT", 320);
        SmallImageList = new ImageList { ImageSize = new Size(1, 25) };

        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);

        DrawColumnHeader += OnDrawColumnHeader;
        DrawItem += OnDrawItem;
        DrawSubItem += OnDrawSubItem;
        Resize += (_, _) => UpdateColumns();
    }

    private int S(int value) => (int)Math.Round(value * DeviceDpi / 96.0);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);

        try
        {
            SetWindowTheme(Handle, "DarkMode_Explorer", null);
        }
        catch
        {
            // Keep the default scrollbar theme.
        }
    }

    public void AddEvent(DateTime time, string message)
    {
        Items.Insert(0, new ListViewItem(new[] { time.ToString("HH:mm:ss"), message }));
        while (Items.Count > 300)
            Items.RemoveAt(Items.Count - 1);
        if (Items.Count > 0)
            Items[0].EnsureVisible();
    }

    public void ClearAll() => Items.Clear();

    private void UpdateColumns()
    {
        if (Columns.Count < 2) return;
        int timeWidth = S(70);
        Columns[0].Width = timeWidth;
        Columns[1].Width = Math.Max(80, ClientSize.Width - timeWidth - S(18));
    }

    private void OnDrawColumnHeader(object? sender, DrawListViewColumnHeaderEventArgs e)
    {
        using (var bg = new SolidBrush(UiTheme.SurfaceAlt))
            e.Graphics.FillRectangle(bg, e.Bounds);
        using (var pen = new Pen(UiTheme.Border))
            e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);

        var textBounds = new Rectangle(e.Bounds.X + S(4), e.Bounds.Y, e.Bounds.Width - S(8), e.Bounds.Height);
        TextRenderer.DrawText(e.Graphics, e.Header?.Text ?? "", HeaderFont, textBounds,
            UiTheme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
    }

    private void OnDrawItem(object? sender, DrawListViewItemEventArgs e)
    {
        var color = e.Item!.Selected
            ? Color.FromArgb(34, 46, 59)
            : e.ItemIndex % 2 == 0 ? UiTheme.Surface : UiTheme.SurfaceAlt;

        using var brush = new SolidBrush(color);
        e.Graphics.FillRectangle(brush, e.Bounds);
    }

    private void OnDrawSubItem(object? sender, DrawListViewSubItemEventArgs e)
    {
        var textBounds = new Rectangle(e.Bounds.X + S(4), e.Bounds.Y, e.Bounds.Width - S(8), e.Bounds.Height);
        var color = e.ColumnIndex == 0 ? UiTheme.Dim : UiTheme.Text;
        TextRenderer.DrawText(e.Graphics, e.SubItem?.Text ?? "", Font, textBounds, color,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
    }
}
