using System.Diagnostics;
using System.Reflection;

namespace NetWatch;

internal sealed class TrayApp : ApplicationContext
{
    private const string ShowEventName = @"Local\NetWatch.ShowWindow";

    private readonly Settings _settings;
    private readonly SessionStats _stats;
    private readonly MonitorEngine _engine;
    private readonly MainForm _form;
    private readonly NotifyIcon _tray;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _statusItem;
    private readonly ToolStripMenuItem _pauseItem;
    private readonly ToolStripMenuItem _startWithWindowsItem;
    private readonly ToolStripMenuItem _startMinimizedItem;
    private readonly EventWaitHandle _showEvent;

    private readonly List<CheckPoint> _history = new();
    private CancellationTokenSource? _loopCts;
    private CheckResult? _latest;
    private bool _paused;
    private bool _exiting;
    private bool _notifiedHidden;
    private bool _trayCleanedUp;
    private LinkStatus _trayIconStatus = LinkStatus.Unknown;
    private bool _trayIconPaused;
    private int _checking;

    public TrayApp(bool startMinimized)
    {
        AppPaths.EnsureInitialized();
        _settings = Settings.Load();
        _settings.Normalize();
        DataStore.CleanupOldLogs(_settings.RetentionDays);

        var summary = DataStore.ReadToday(_settings.HistoryPoints);
        _stats = new SessionStats();
        _stats.SeedFromToday(summary.Checks, summary.Online, summary.Limited, summary.Offline,
            summary.LatencySum, summary.LatencyCount);
        _history.AddRange(summary.History);

        _form = new MainForm();
        MainForm = _form; // Lets the application context exit cleanly when exiting.
        _ = _form.Handle; // Create the handle now so background checks can marshal UI updates.
        _engine = new MonitorEngine(_settings);

        _form.CheckNowRequested += () => RunManualCheck();
        _form.PauseToggleRequested += () => SetPaused(!_paused);
        _form.IntervalChanged += ChangeInterval;
        _form.ResetNetworkRequested += ResetNetwork;
        _form.ClearLogsRequested += ClearLogs;
        _form.OpenLogsRequested += OpenLogsFolder;
        _form.HiddenToTray += OnHiddenToTray;

        _form.SetEvents(DataStore.ReadTodayEvents(200));

        _statusItem = new ToolStripMenuItem("Status: starting\u2026") { Enabled = false };
        _pauseItem = new ToolStripMenuItem("Pause monitoring");
        _startWithWindowsItem = new ToolStripMenuItem("Start with Windows") { CheckOnClick = false };
        _startMinimizedItem = new ToolStripMenuItem("Start minimized to tray") { CheckOnClick = false };

        _menu = BuildMenu();
        _tray = new NotifyIcon
        {
            Icon = TrayIconFactory.GetStatusIcon(LinkStatus.Unknown, paused: false),
            Text = "NetWatch \u2014 starting\u2026",
            Visible = true,
            ContextMenuStrip = _menu,
        };
        _tray.DoubleClick += (_, _) => ShowDashboard();

        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        _ = Task.Run(WatchShowSignal);

        if (_settings.StartWithWindows || StartupRegistration.IsEnabled())
            StartupRegistration.Apply(_settings.StartWithWindows);

        _settings.Save();
        DataStore.AppendEvent(DateTime.Now,
            $"Monitoring started \u00b7 interval {_settings.IntervalSeconds}s \u00b7 v{AppVersion}");
        _form.AddEvent(DateTime.Now, "Monitoring started");

        bool firstRun = !_settings.LoadedFromDisk;
        bool hide = !firstRun && (startMinimized || _settings.StartMinimized);
        if (!hide)
            _form.ShowDashboard();

        RefreshUi();
        StartLoop(immediate: true);
    }

    private static string AppVersion =>
        Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";

    private ContextMenuStrip BuildMenu()
    {
        var menu = new ContextMenuStrip
        {
            BackColor = UiTheme.Surface,
            ForeColor = UiTheme.Text,
            Font = UiTheme.FontBody,
            ShowImageMargin = false,
            Renderer = new ToolStripProfessionalRenderer(new DarkColorTable()) { RoundedEdges = false },
        };

        _statusItem.ForeColor = UiTheme.Muted;

        var dashboardItem = new ToolStripMenuItem("Open dashboard");
        dashboardItem.Click += (_, _) => ShowDashboard();

        var checkNowItem = new ToolStripMenuItem("Check now");
        checkNowItem.Click += (_, _) => RunManualCheck();

        var resetItem = new ToolStripMenuItem("Change IP / reset network");
        resetItem.Click += (_, _) => ResetNetwork();

        _pauseItem.Click += (_, _) => SetPaused(!_paused);

        _startWithWindowsItem.Click += (_, _) =>
            ChangeStartWithWindows(!_settings.StartWithWindows);

        _startMinimizedItem.Click += (_, _) =>
            ChangeStartMinimized(!_settings.StartMinimized);

        var logsItem = new ToolStripMenuItem("Open logs folder");
        logsItem.Click += (_, _) => OpenLogsFolder();

        var clearLogsItem = new ToolStripMenuItem("Clear logs");
        clearLogsItem.Click += (_, _) => ClearLogs();

        var aboutItem = new ToolStripMenuItem("About NetWatch");
        aboutItem.Click += (_, _) => ShowAbout();

        var exitItem = new ToolStripMenuItem("Exit");
        exitItem.Click += (_, _) => ExitApp();

        menu.Items.AddRange(new ToolStripItem[]
        {
            _statusItem,
            new ToolStripSeparator(),
            dashboardItem,
            checkNowItem,
            resetItem,
            _pauseItem,
            new ToolStripSeparator(),
            _startWithWindowsItem,
            _startMinimizedItem,
            logsItem,
            clearLogsItem,
            aboutItem,
            new ToolStripSeparator(),
            exitItem,
        });

        menu.Opening += (_, _) =>
        {
            _startWithWindowsItem.Checked = _settings.StartWithWindows;
            _startMinimizedItem.Checked = _settings.StartMinimized;
            _pauseItem.Text = _paused ? "Resume monitoring" : "Pause monitoring";
        };

        foreach (ToolStripItem item in menu.Items)
            item.ForeColor = UiTheme.Text;

        _statusItem.ForeColor = UiTheme.Muted;
        return menu;
    }

    private void WatchShowSignal()
    {
        try
        {
            while (!_exiting)
            {
                _showEvent.WaitOne();
                if (_exiting) break;
                PostToUi(ShowDashboard);
            }
        }
        catch (ObjectDisposedException)
        {
            // Application is exiting.
        }
        catch
        {
            // ignored
        }
    }

    private void PostToUi(Action action)
    {
        try
        {
            if (_exiting || _form.IsDisposed) return;
            if (_form.InvokeRequired)
                _form.BeginInvoke(action);
            else
                action();
        }
        catch
        {
            // Form may be closing.
        }
    }

    private void ShowDashboard()
    {
        PostToUi(() =>
        {
            if (_exiting) return;
            _form.ShowDashboard();
        });
    }

    private void OnHiddenToTray()
    {
        if (_notifiedHidden || !_settings.NotifyOnStatusChange) return;
        _notifiedHidden = true;
        NotificationToast.ShowNotification(
            "Still running in the background",
            "Monitoring continues. Use the tray icon to open the dashboard or exit.",
            UiTheme.Accent,
            ShowDashboard);
    }

    private void StartLoop(bool immediate)
    {
        StopLoop();
        var cts = new CancellationTokenSource();
        _loopCts = cts;

        _ = Task.Run(async () =>
        {
            if (immediate)
                await RunCheckAsync(ct: cts.Token);

            while (!cts.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(_settings.IntervalSeconds), cts.Token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                await RunCheckAsync(ct: cts.Token);
            }
        });
    }

    private void StopLoop()
    {
        try { _loopCts?.Cancel(); } catch { }
        _loopCts = null;
    }

    private void RunManualCheck()
    {
        _ = Task.Run(() => RunCheckAsync(ct: CancellationToken.None));
    }

    private async Task RunCheckAsync(CancellationToken ct)
    {
        if (Interlocked.Exchange(ref _checking, 1) == 1)
            return;

        try
        {
            var previous = _latest;
            var result = await _engine.RunAsync(ct).ConfigureAwait(false);

            var changes = ChangeDetector.Compare(previous, result);
            _latest = result;
            _stats.Record(result);
            DataStore.AppendCheck(result);

            var checkReport = DataStore.FormatCheckReport(result);
            DataStore.AppendEvent(result.Timestamp, checkReport);

            foreach (var change in changes)
                DataStore.AppendEvent(result.Timestamp, change);

            _history.Add(new CheckPoint(result.Timestamp, result.Status, result.LatencyMs));
            while (_history.Count > _settings.HistoryPoints)
                _history.RemoveAt(0);

            var historySnapshot = _history.ToList();
            var changeSnapshot = changes.ToList();

            PostToUi(() =>
            {
                if (_exiting) return;

                _form.AddEvent(result.Timestamp, checkReport);
                foreach (var change in changeSnapshot)
                    _form.AddEvent(result.Timestamp, change);

                _form.ApplyState(result, _stats, historySnapshot, _paused,
                    _settings.IntervalSeconds, _settings.HistoryPoints);

                UpdateTrayStatus(result);
                NotifyStatusChange(previous, result);
            });
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Monitor is stopping or being reconfigured.
        }
        catch (Exception ex)
        {
            DataStore.AppendEvent(DateTime.Now, $"Check failed: {ex.Message}");
            PostToUi(() =>
            {
                if (_exiting) return;
                _form.AddEvent(DateTime.Now, $"Check failed: {ex.Message}");
            });
        }
        finally
        {
            Interlocked.Exchange(ref _checking, 0);
        }
    }

    private void NotifyStatusChange(CheckResult? previous, CheckResult result)
    {
        if (!_settings.NotifyOnStatusChange || previous is null || previous.Status == result.Status)
            return;

        if (result.Status == LinkStatus.Offline)
        {
            NotificationToast.ShowNotification(
                "Internet connection lost",
                string.IsNullOrWhiteSpace(result.StatusDetail) ? "No internet access" : result.StatusDetail,
                UiTheme.Red,
                ShowDashboard);
        }
        else if (result.Status == LinkStatus.Limited)
        {
            NotificationToast.ShowNotification(
                "Limited connectivity",
                result.StatusDetail,
                UiTheme.Amber,
                ShowDashboard);
        }
        else if (previous.Status is LinkStatus.Offline or LinkStatus.Limited)
        {
            string latency = result.LatencyMs is double ms ? $" \u00b7 {ms:0} ms" : "";
            NotificationToast.ShowNotification(
                "Internet connection restored",
                $"{result.StatusDetail}{latency}",
                UiTheme.Green,
                ShowDashboard);
        }
    }

    private void UpdateTrayStatus(CheckResult? result)
    {
        var status = result?.Status ?? LinkStatus.Unknown;

        // Only touch the shell icon when the state actually changes. Re-sending
        // the same image on every check makes Explorer re-register the icon and
        // can leave stale copies in the taskbar overflow.
        if (status != _trayIconStatus || _paused != _trayIconPaused)
        {
            _tray.Icon = TrayIconFactory.GetStatusIcon(status, _paused);
            _trayIconStatus = status;
            _trayIconPaused = _paused;
        }

        string state = _paused ? "Paused" : Friendly(status);
        string latency = !_paused && result?.LatencyMs is double ms ? $" \u00b7 {ms:0} ms" : "";
        string trayText = Truncate($"NetWatch \u2014 {state}{latency}", 63);
        if (_tray.Text != trayText)
            _tray.Text = trayText;

        if (_paused)
        {
            _statusItem.Text = "Status: paused";
        }
        else
        {
            string detail = result is null ? "starting\u2026" : $"{Friendly(status)} \u00b7 {result.Timestamp:HH:mm:ss}";
            _statusItem.Text = Truncate($"Status: {detail}", 70);
        }

        _pauseItem.Text = _paused ? "Resume monitoring" : "Pause monitoring";
    }

    private static string Friendly(LinkStatus status) => status switch
    {
        LinkStatus.Online => "Online",
        LinkStatus.Limited => "Limited",
        LinkStatus.Offline => "Offline",
        LinkStatus.Checking => "Checking",
        _ => "Starting",
    };

    private void RefreshUi()
    {
        var historySnapshot = _history.ToList();
        PostToUi(() =>
        {
            if (_exiting) return;
            _form.ApplyState(_latest, _stats, historySnapshot, _paused,
                _settings.IntervalSeconds, _settings.HistoryPoints);
            UpdateTrayStatus(_latest);
        });
    }

    private void SetPaused(bool paused)
    {
        if (_paused == paused) return;
        _paused = paused;

        if (paused)
            StopLoop();
        else
            StartLoop(immediate: true);

        string message = paused ? "Monitoring paused" : "Monitoring resumed";
        DataStore.AppendEvent(DateTime.Now, message);
        _form.AddEvent(DateTime.Now, message);
        RefreshUi();
    }

    private void ChangeInterval(int seconds)
    {
        seconds = Math.Clamp(seconds, 10, 3600);
        if (_settings.IntervalSeconds == seconds) return;

        _settings.IntervalSeconds = seconds;
        _settings.Save();
        DataStore.AppendEvent(DateTime.Now, $"Check interval changed to {seconds}s");
        _form.AddEvent(DateTime.Now, $"Check interval changed to {seconds}s");

        if (!_paused)
            StartLoop(immediate: true);
        else
            RefreshUi();
    }

    private void ResetNetwork()
    {
        var (requested, process) = NetworkActions.RequestReset(_form);
        if (!requested)
            return;

        if (process is null)
        {
            DataStore.AppendEvent(DateTime.Now, "Network reset completed");
            _form.AddEvent(DateTime.Now, "Network reset completed");
            _ = Task.Run(() => RunCheckAsync(CancellationToken.None));
            return;
        }

        DataStore.AppendEvent(DateTime.Now, "Network reset started (elevated)");
        _form.AddEvent(DateTime.Now, "Network reset started (elevated)");

        _ = Task.Run(async () =>
        {
            try { process.WaitForExit(60000); } catch { }
            await RunCheckAsync(CancellationToken.None);
        });
    }

    private void ClearLogs()
    {
        var answer = MessageBox.Show(
            _form,
            "Clear all check history and event logs?\n\n" +
            "Today's and older CSV/log files will be deleted. Monitoring continues and new logs are written from now on.\n\n" +
            "Continue?",
            "Clear logs",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2);

        if (answer != DialogResult.Yes)
            return;

        int deleted = DataStore.ClearLogs();

        _history.Clear();
        _stats.ResetToday();
        _form.SetEvents(Array.Empty<(DateTime, string)>());
        RefreshUi();

        string message = deleted == 1 ? "Logs cleared \u00b7 1 file removed" : $"Logs cleared \u00b7 {deleted} files removed";
        DataStore.AppendEvent(DateTime.Now, message);
        _form.AddEvent(DateTime.Now, message);
    }

    private void ChangeStartWithWindows(bool enabled)
    {
        _settings.StartWithWindows = enabled;
        _settings.Save();
        StartupRegistration.Apply(enabled);
        _startWithWindowsItem.Checked = enabled;

        string message = enabled ? "Enabled start with Windows" : "Disabled start with Windows";
        DataStore.AppendEvent(DateTime.Now, message);
        _form.AddEvent(DateTime.Now, message);
        RefreshUi();
    }

    private void ChangeStartMinimized(bool enabled)
    {
        _settings.StartMinimized = enabled;
        _settings.Save();
        _startMinimizedItem.Checked = enabled;

        string message = enabled ? "Enabled start minimized to tray" : "Disabled start minimized to tray";
        DataStore.AppendEvent(DateTime.Now, message);
        _form.AddEvent(DateTime.Now, message);
        RefreshUi();
    }

    private static void OpenLogsFolder()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = AppPaths.LogsDirectory,
                UseShellExecute = true,
            });
        }
        catch
        {
            // ignored
        }
    }

    private void ShowAbout()
    {
        string text =
            $"NetWatch {AppVersion}{Environment.NewLine}{Environment.NewLine}" +
            "Portable background network monitor." + Environment.NewLine + Environment.NewLine +
            $"Data folder:{Environment.NewLine}{AppPaths.BaseDirectory}" + Environment.NewLine + Environment.NewLine +
            "Connectivity probe: 204 No Content + ICMP + TCP + DNS." + Environment.NewLine +
            "Public IP / ISP lookup: ipify, ipinfo.io, ipapi.co.";
        MessageBox.Show(text, "About NetWatch", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void ExitApp()
    {
        if (_exiting) return;
        _exiting = true;

        try { DataStore.AppendEvent(DateTime.Now, "Monitoring stopped"); } catch { }
        StopLoop();
        _settings.Save();

        try { _showEvent.Dispose(); } catch { }

        NotificationToast.Shutdown();

        CleanupTray();
        _menu.Dispose();
        _engine.Dispose();

        _form.AllowClose = true;
        _form.Close();
        _form.Dispose();

        ExitThread();
    }

    private void CleanupTray()
    {
        if (_trayCleanedUp) return;
        _trayCleanedUp = true;

        try
        {
            _tray.Visible = false;
            // Windows 10 keeps showing the last tray frame if only Visible is
            // cleared, so drop the icon reference as well and then dispose.
            _tray.Icon = null;
        }
        catch
        {
            // The shell may already be shutting down.
        }

        try { _tray.Dispose(); } catch { }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            CleanupTray();

        base.Dispose(disposing);
    }

    private static string Truncate(string text, int max) =>
        text.Length <= max ? text : text[..(max - 1)] + "\u2026";
}
