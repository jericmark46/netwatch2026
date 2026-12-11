using System.Runtime.InteropServices;

namespace NetWatch;

internal sealed class MainForm : Form
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaUseImmersiveDarkModeLegacy = 19;
    public event Action? CheckNowRequested;
    public event Action? PauseToggleRequested;
    public event Action<int>? IntervalChanged;
    public event Action? ResetNetworkRequested;
    public event Action? ClearLogsRequested;
    public event Action? OpenLogsRequested;
    public event Action? HiddenToTray;

    public bool AllowClose { get; set; }

    private readonly HeaderPanel _header = new();
    private readonly UiCard _cardV4 = new() { Title = "PUBLIC IPV4", ValueFont = UiTheme.FontValueSmall, SingleLineValue = true };
    private readonly UiCard _cardV6 = new() { Title = "PUBLIC IPV6", ValueFont = UiTheme.FontValueIp, SingleLineValue = true };
    private readonly UiCard _cardIsp = new() { Title = "ISP / ASN" };
    private readonly UiCard _cardLocation = new() { Title = "LOCATION" };
    private readonly UiCard _cardConnection = new() { Title = "CONNECTION" };
    private readonly UiCard _cardDns = new() { Title = "CHECKS & DNS" };
    private readonly UiCard _cardLocal = new() { Title = "LOCAL NETWORK" };
    private readonly ChartSection _chartSection = new();
    private readonly EventsSection _eventsSection = new();

    private readonly ComboBox _intervalBox = new();
    private readonly Button _pauseButton;
    private readonly ToolTip _toolTip = new();

    private bool _suppressEvents;
    private bool _paused;
    private int _historyPoints = 120;

    private sealed record IntervalItem(string Label, int Seconds)
    {
        public override string ToString() => Label;
    }

    public MainForm()
    {
        Text = "NetWatch \u2014 Network Monitor";
        BackColor = UiTheme.Bg;
        ForeColor = UiTheme.Text;
        Font = UiTheme.FontBody;
        ClientSize = new Size(1120, 646);
        MinimumSize = new Size(1000, 560);
        StartPosition = FormStartPosition.CenterScreen;
        Icon = TrayIconFactory.LoadAppIcon();
        DoubleBuffered = true;

        _pauseButton = MakeButton("Pause", accent: false, width: 84);

        BuildUi();
        WireEvents();
    }

    private void BuildUi()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Bg,
            ColumnCount = 1,
            RowCount = 5,
            Padding = new Padding(18, 16, 18, 10),
            Margin = new Padding(0),
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 90));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 104));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 164));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        Controls.Add(root);

        _header.Dock = DockStyle.Fill;
        _header.Margin = new Padding(0, 0, 0, 12);
        root.Controls.Add(_header, 0, 0);

        var cardsA = NewGrid(4);
        cardsA.Margin = new Padding(0, 0, 0, 10);
        AddCard(cardsA, _cardV4, 0, rightGap: true);
        AddCard(cardsA, _cardV6, 1, rightGap: true);
        AddCard(cardsA, _cardIsp, 2, rightGap: true);
        AddCard(cardsA, _cardLocation, 3, rightGap: false);
        root.Controls.Add(cardsA, 0, 1);

        var cardsB = NewGrid(4);
        cardsB.Margin = new Padding(0, 0, 0, 10);
        AddCard(cardsB, _cardConnection, 0, rightGap: true, span: 2);
        AddCard(cardsB, _cardDns, 2, rightGap: true);
        AddCard(cardsB, _cardLocal, 3, rightGap: false);
        root.Controls.Add(cardsB, 0, 2);

        var content = NewGrid(4);
        content.Margin = new Padding(0, 0, 0, 10);
        _chartSection.Dock = DockStyle.Fill;
        _chartSection.Margin = new Padding(0, 0, 10, 0);
        content.Controls.Add(_chartSection, 0, 0);
        content.SetColumnSpan(_chartSection, 2);

        _eventsSection.Dock = DockStyle.Fill;
        _eventsSection.Margin = new Padding(0);
        content.Controls.Add(_eventsSection, 2, 0);
        content.SetColumnSpan(_eventsSection, 2);
        root.Controls.Add(content, 0, 3);

        var footer = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Bg,
            Margin = new Padding(0),
            Padding = new Padding(0, 0, 6, 0),
        };
        root.Controls.Add(footer, 0, 4);

        var left = new FlowLayoutPanel
        {
            Dock = DockStyle.Left,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = UiTheme.Bg,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };

        var everyLabel = new Label
        {
            Text = "Check every",
            AutoSize = true,
            ForeColor = UiTheme.Muted,
            BackColor = UiTheme.Bg,
            Margin = new Padding(0, 9, 8, 0),
        };
        left.Controls.Add(everyLabel);

        foreach (var item in new[]
                 {
                     new IntervalItem("10 seconds", 10),
                     new IntervalItem("15 seconds", 15),
                     new IntervalItem("30 seconds", 30),
                     new IntervalItem("60 seconds", 60),
                     new IntervalItem("2 minutes", 120),
                     new IntervalItem("5 minutes", 300),
                 })
        {
            _intervalBox.Items.Add(item);
        }

        _intervalBox.Width = 110;
        _intervalBox.Height = 28;
        _intervalBox.FlatStyle = FlatStyle.Flat;
        _intervalBox.DropDownStyle = ComboBoxStyle.DropDownList;
        _intervalBox.DrawMode = DrawMode.OwnerDrawFixed;
        _intervalBox.ItemHeight = 20;
        _intervalBox.BackColor = UiTheme.SurfaceAlt;
        _intervalBox.ForeColor = UiTheme.Text;
        _intervalBox.Margin = new Padding(0, 4, 0, 0);
        _intervalBox.DrawItem += OnIntervalDrawItem;
        left.Controls.Add(_intervalBox);

        var right = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = UiTheme.Bg,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };

        var checkNow = MakeButton("Check now", accent: true, width: 100);
        checkNow.Click += (_, _) => CheckNowRequested?.Invoke();

        var resetNetwork = MakeButton("Reset network", accent: false, width: 120);
        resetNetwork.Click += (_, _) => ResetNetworkRequested?.Invoke();

        var clearLogs = MakeButton("Clear logs", accent: false, width: 92);
        clearLogs.Click += (_, _) => ClearLogsRequested?.Invoke();

        var openLogs = MakeButton("Open logs", accent: false, width: 92);
        openLogs.Click += (_, _) => OpenLogsRequested?.Invoke();

        _pauseButton.Click += (_, _) => PauseToggleRequested?.Invoke();

        right.Controls.Add(checkNow);
        right.Controls.Add(_pauseButton);
        right.Controls.Add(resetNetwork);
        right.Controls.Add(clearLogs);
        right.Controls.Add(openLogs);

        footer.Controls.Add(left);
        footer.Controls.Add(right);

        _toolTip.SetToolTip(openLogs, AppPaths.LogsDirectory);
        _toolTip.SetToolTip(checkNow, "Run a connectivity check immediately (Ctrl+R)");
        _toolTip.SetToolTip(_pauseButton, "Pause or resume background monitoring");
        _toolTip.SetToolTip(resetNetwork, "Renew your DHCP lease and flush DNS. Requires admin; may briefly disconnect and can change your IP.");
        _toolTip.SetToolTip(clearLogs, "Delete all check history and event logs.");
    }

    private void WireEvents()
    {
        _intervalBox.SelectedIndexChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            if (_intervalBox.SelectedItem is IntervalItem item)
                IntervalChanged?.Invoke(item.Seconds);
        };

        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape)
            {
                HideToTray();
            }
            else if (e.Control && e.KeyCode == Keys.R)
            {
                CheckNowRequested?.Invoke();
            }
        };
    }

    private static TableLayoutPanel NewGrid(int columns)
    {
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Bg,
            ColumnCount = columns,
            RowCount = 1,
            Margin = new Padding(0),
        };
        for (int i = 0; i < columns; i++)
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / columns));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        return grid;
    }

    private static void AddCard(TableLayoutPanel grid, UiCard card, int column, bool rightGap, int span = 1)
    {
        card.Dock = DockStyle.Fill;
        card.Margin = new Padding(0, 0, rightGap ? 10 : 0, 0);
        grid.Controls.Add(card, column, 0);
        if (span > 1)
            grid.SetColumnSpan(card, span);
    }

    private static Button MakeButton(string text, bool accent, int width)
    {
        var button = new Button
        {
            Text = text,
            Width = width,
            Height = 30,
            FlatStyle = FlatStyle.Flat,
            BackColor = accent ? Color.FromArgb(25, 61, 39) : UiTheme.SurfaceAlt,
            ForeColor = accent ? Color.FromArgb(190, 255, 200) : UiTheme.Text,
            Font = UiTheme.FontBody,
            Cursor = Cursors.Hand,
            Margin = new Padding(8, 5, 0, 0),
            UseVisualStyleBackColor = false,
        };
        button.FlatAppearance.BorderColor = accent ? Color.FromArgb(51, 128, 66) : UiTheme.Border;
        button.FlatAppearance.MouseOverBackColor = accent
            ? Color.FromArgb(33, 78, 49)
            : Color.FromArgb(33, 44, 56);
        button.FlatAppearance.MouseDownBackColor = accent
            ? Color.FromArgb(20, 48, 31)
            : Color.FromArgb(24, 33, 43);
        return button;
    }

    private void OnIntervalDrawItem(object? sender, DrawItemEventArgs e)
    {
        var selected = (e.State & DrawItemState.Selected) != 0;
        using var bg = new SolidBrush(selected ? UiTheme.SurfaceAlt : UiTheme.Surface);
        e.Graphics.FillRectangle(bg, e.Bounds);

        string text = e.Index >= 0 && e.Index < _intervalBox.Items.Count
            ? _intervalBox.Items[e.Index]?.ToString() ?? ""
            : _intervalBox.Text;

        TextRenderer.DrawText(e.Graphics, text, UiTheme.FontBody, e.Bounds, UiTheme.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
    }

    public void ApplyState(
        CheckResult? result,
        SessionStats stats,
        IReadOnlyList<CheckPoint> history,
        bool paused,
        int intervalSeconds,
        int historyPoints)
    {
        _paused = paused;
        _historyPoints = historyPoints;
        _pauseButton.Text = paused ? "Resume" : "Pause";
        _header.SetState(result, stats, paused, intervalSeconds);
        _chartSection.Chart.SetData(history, historyPoints);

        var avg = stats.AverageLatency is double a ? $"{a:0} ms avg" : "no latency yet";
        string checksLabel = stats.ChecksToday == 1 ? "1 check" : $"{stats.ChecksToday:N0} checks";
        _chartSection.Subtitle =
            $"{stats.UptimePercent:0.0}% uptime \u00b7 {checksLabel} today \u00b7 {avg}";

        UpdateCards(result);
        UpdateIntervalControl(intervalSeconds);
    }

    private void UpdateCards(CheckResult? result)
    {
        var net = result?.Network;

        _cardV4.Value = result?.PublicIPv4 ?? "\u2014";
        _cardV4.Sub = result?.PublicIPv4 is null
            ? "Not detected"
            : result.PublicStale ? "last known \u00b7 offline" : $"as of {result.Timestamp:HH:mm:ss}";
        _cardV4.ValueColor = result?.PublicIPv4 is null ? UiTheme.Dim : UiTheme.Text;

        _cardV6.Value = result?.PublicIPv6 ?? "\u2014";
        _cardV6.Sub = result?.PublicIPv6 is null
            ? "No IPv6 route detected"
            : result.PublicStale ? "last known \u00b7 offline" : $"as of {result.Timestamp:HH:mm:ss}";
        _cardV6.ValueColor = result?.PublicIPv6 is null ? UiTheme.Dim : UiTheme.Text;

        var geo = result?.Geo;
        _cardIsp.Value = string.IsNullOrWhiteSpace(geo?.Isp) ? "\u2014" : geo!.Isp;
        _cardIsp.Sub = geo is null
            ? "Lookup unavailable"
            : string.Join(" \u00b7 ", new[] { geo.Asn, geo.Country }.Where(s => !string.IsNullOrWhiteSpace(s)));

        _cardLocation.Value = string.IsNullOrWhiteSpace(geo?.Location) ? "\u2014" : geo!.Location;
        _cardLocation.Sub = string.IsNullOrWhiteSpace(geo?.Timezone) ? "Geo lookup unavailable" : geo!.Timezone;

        _cardConnection.Rows.Clear();
        _cardConnection.Rows.Add(("Network", net?.NetworkLabel ?? "\u2014"));

        if (net is not null && net.ConnectionKind == "Wi-Fi")
        {
            var details = new List<string>();
            if (!string.IsNullOrWhiteSpace(net.Ssid)) details.Add(net.Ssid);
            if (net.SignalPercent is int signal) details.Add($"{signal}%");
            if (!string.IsNullOrWhiteSpace(net.WifiBand)) details.Add(net.WifiBand);
            if (net.WifiChannel is int channel) details.Add($"ch {channel}");
            if (!string.IsNullOrWhiteSpace(net.WifiRadio)) details.Add(net.WifiRadio);
            if (details.Count > 0)
                _cardConnection.Rows.Add(("Wi-Fi details", string.Join(" \u00b7 ", details)));
        }

        if (net?.MobileActive == true)
        {
            string mobile = net.MobileGeneration ?? "Unknown";
            if (!string.IsNullOrWhiteSpace(net.MobileProvider))
                mobile += $" \u00b7 {net.MobileProvider}";
            if (net.MobileSignalPercent is int mobileSignal)
                mobile += $" \u00b7 {mobileSignal}%";
            _cardConnection.Rows.Add(("Mobile", mobile));
        }

        _cardConnection.Rows.Add(("Adapter", net?.AdapterName ?? "\u2014"));
        _cardConnection.Rows.Add(("Local IPv4", JoinAddresses(net?.Ipv4)));
        _cardConnection.Rows.Add(("Local IPv6", JoinAddresses(net?.Ipv6)));

        string vpn = net?.VpnActive == true
            ? $"Connected{(!string.IsNullOrWhiteSpace(net.VpnName) ? $" \u00b7 {net.VpnName}" : "")}"
            : "Not detected";
        _cardConnection.Rows.Add(("VPN", vpn));
        _cardConnection.Invalidate();

        _cardDns.Rows.Clear();
        _cardDns.Rows.Add(("Ping", result is null
            ? "\u2014"
            : result.PingOk ? "OK" : "failed"));
        _cardDns.Rows.Add(("TCP probe", result is null
            ? "\u2014"
            : result.TcpOk ? "OK" : "failed"));
        _cardDns.Rows.Add(("DNS lookup", result is null
            ? "\u2014"
            : result.DnsOk ? $"OK \u00b7 {result.DnsMs ?? 0} ms" : "failed"));
        _cardDns.Rows.Add(("HTTP probe", result is null
            ? "\u2014"
            : result.HttpStatus is int status ? status.ToString() : "blocked"));
        _cardDns.Rows.Add(("IPv4 DNS",
            net is null || net.DnsV4.Count == 0 ? "Automatic (DHCP)" : JoinAddresses(net.DnsV4, 2)));
        _cardDns.Rows.Add(("IPv6 DNS",
            net is null || net.DnsV6.Count == 0 ? "\u2014" : JoinAddresses(net.DnsV6, 2)));
        _cardDns.Invalidate();

        _cardLocal.Rows.Clear();
        _cardLocal.Rows.Add(("Gateway", JoinAddresses(net?.Gateways)));
        _cardLocal.Rows.Add(("MAC", net?.MacAddress ?? "\u2014"));
        _cardLocal.Rows.Add(("Link speed", net?.SpeedMbps is double speed ? $"{speed:0.#} Mbps" : "\u2014"));
        _cardLocal.Rows.Add(("Address", net?.DhcpEnabled == true ? "DHCP" : "Static"));
        _cardLocal.Rows.Add(("Adapters", net is null ? "\u2014" : $"{Math.Max(1, net.ActiveAdapterCount)} active"));
        _cardLocal.Invalidate();
    }

    private void UpdateIntervalControl(int intervalSeconds)
    {
        _suppressEvents = true;
        try
        {
            int found = -1;
            for (int i = 0; i < _intervalBox.Items.Count; i++)
            {
                if (_intervalBox.Items[i] is IntervalItem item && item.Seconds == intervalSeconds)
                {
                    found = i;
                    break;
                }
            }

            if (found < 0)
            {
                _intervalBox.Items.Add(new IntervalItem($"{intervalSeconds} seconds", intervalSeconds));
                found = _intervalBox.Items.Count - 1;
            }

            if (_intervalBox.SelectedIndex != found)
                _intervalBox.SelectedIndex = found;
        }
        finally
        {
            _suppressEvents = false;
        }
    }

    private static string JoinAddresses(IReadOnlyList<string>? values, int limit = 2)
    {
        if (values is null || values.Count == 0) return "\u2014";
        var shown = values.Take(limit);
        string text = string.Join(", ", shown);
        if (values.Count > limit)
            text += $" +{values.Count - limit}";
        return text;
    }

    public void SetEvents(IEnumerable<(DateTime Time, string Message)> events)
    {
        _eventsSection.List.ClearAll();
        foreach (var (time, message) in events)
            _eventsSection.List.AddEvent(time, message);
    }

    public void AddEvent(DateTime time, string message) => _eventsSection.List.AddEvent(time, message);

    public void ShowDashboard()
    {
        Show();
        if (WindowState == FormWindowState.Minimized)
            WindowState = FormWindowState.Normal;
        Activate();
        BringToFront();
        _header.Invalidate();
    }

    public void HideToTray()
    {
        Hide();
        HiddenToTray?.Invoke();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);

        try
        {
            var area = Screen.FromControl(this).WorkingArea;
            double scale = Math.Max(1.0, DeviceDpi / 96.0);
            int availableWidth = (int)Math.Floor((area.Width - 24) / scale);
            int availableHeight = (int)Math.Floor((area.Height - 24) / scale);

            int width = Math.Min(ClientSize.Width, availableWidth);
            int height = Math.Min(ClientSize.Height, availableHeight);
            if (width != ClientSize.Width || height != ClientSize.Height)
                ClientSize = new Size(width, height);
        }
        catch
        {
            // Keep the default placement.
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);

        try
        {
            int enabled = 1;
            if (DwmSetWindowAttribute(Handle, DwmwaUseImmersiveDarkMode, ref enabled, sizeof(int)) != 0)
                DwmSetWindowAttribute(Handle, DwmwaUseImmersiveDarkModeLegacy, ref enabled, sizeof(int));
        }
        catch
        {
            // Older Windows versions keep the default title bar.
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private const int WmClose = 0x0010;

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmClose && !AllowClose)
        {
            HideToTray();
            return;
        }

        base.WndProc(ref m);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!AllowClose && e.CloseReason is not (CloseReason.WindowsShutDown or CloseReason.TaskManagerClosing))
        {
            e.Cancel = true;
            return;
        }

        base.OnFormClosing(e);
    }
}
