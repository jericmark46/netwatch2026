using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace NetWatch;

internal sealed class EventListView : ListView
{
    private static readonly Font HeaderFont = UiTheme.FontTitle;

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hWnd, string? subAppName, string? subIdList);

    [DllImport("user32.dll")]
    private static extern bool ShowScrollBar(IntPtr hWnd, int wBar, bool bShow);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    private const int SbHorz = 0;
    private const int SbVert = 1;
    private const int MaxEvents = 300;

    private const int LvmGetExtendedListViewStyle = 0x1033;
    private const int LvmSetExtendedListViewStyle = 0x1036;
    private const int LvsExDoubleBuffer = 0x00010000;

    private void HideScrollBars()
    {
        try
        {
            ShowScrollBar(Handle, SbHorz, false);
            ShowScrollBar(Handle, SbVert, false);
        }
        catch
        {
            // Keep the native scrollbars if they cannot be hidden.
        }
    }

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

        // A native ListView does not honour WinForms double buffering on its own;
        // both of these are needed to stop ownerdraw rows from blanking on update.
        DoubleBuffered = true;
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

        // On Windows 10 the themed scrollbar still paints a bright arrow button;
        // hide the native bars and keep mouse-wheel scrolling.
        HideScrollBars();
        EnableNativeDoubleBuffer();
        UpdateColumns();
    }

    private void EnableNativeDoubleBuffer()
    {
        try
        {
            long style = SendMessage(Handle, LvmGetExtendedListViewStyle, IntPtr.Zero, IntPtr.Zero).ToInt64();
            SendMessage(Handle, LvmSetExtendedListViewStyle,
                new IntPtr(LvsExDoubleBuffer), new IntPtr(style | LvsExDoubleBuffer));
        }
        catch
        {
            // Fall back to the WinForms-level double buffer.
        }
    }

    private static ListViewItem CreateItem(DateTime time, string message) =>
        new(new[] { time.ToString("HH:mm:ss"), message });

    private void TrimItems()
    {
        while (Items.Count > MaxEvents)
            Items.RemoveAt(Items.Count - 1);
    }

    /// <summary>Replace the whole list in one paint pass (used at startup and when logs are cleared).</summary>
    public void SetEvents(IEnumerable<(DateTime Time, string Message)> events)
    {
        BeginUpdate();
        try
        {
            Items.Clear();
            foreach (var (time, message) in events)
                Items.Insert(0, CreateItem(time, message));
            TrimItems();
            HideScrollBars();
        }
        finally
        {
            EndUpdate();
        }
    }

    public void AddEvent(DateTime time, string message)
    {
        // Batch the insert + trim + scrollbar hide + scroll into one update so
        // rows never flash blank and the native bars never paint between steps.
        BeginUpdate();
        try
        {
            Items.Insert(0, CreateItem(time, message));
            TrimItems();
            // Inserting items makes the native control re-show its scrollbars;
            // hide them while redraw is suppressed.
            HideScrollBars();
            if (Items.Count > 0)
                Items[0].EnsureVisible();
        }
        finally
        {
            EndUpdate();
        }
    }

    public void ClearAll()
    {
        BeginUpdate();
        try
        {
            Items.Clear();
            HideScrollBars();
        }
        finally
        {
            EndUpdate();
        }
    }

    private void UpdateColumns()
    {
        if (Columns.Count < 2) return;
        int timeWidth = S(70);
        Columns[0].Width = timeWidth;
        // Leave a small gap so the ListView never decides it needs a horizontal bar.
        Columns[1].Width = Math.Max(80, Width - timeWidth - S(2));
        HideScrollBars();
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
