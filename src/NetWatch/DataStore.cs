using System.Globalization;
using System.Text;

namespace NetWatch;

internal sealed record TodaySummary(
    List<CheckPoint> History,
    int Checks,
    int Online,
    int Limited,
    int Offline,
    double LatencySum,
    int LatencyCount);

internal static class DataStore
{
    private const string CheckHeader =
        "timestamp,status,detail,latency_ms,ping_ok,tcp_ok,dns_ok,dns_ms,http_status," +
        "public_ipv4,public_ipv6,isp,asn,country,city,region,timezone," +
        "network_type,connection_kind,adapter,ssid,wifi_signal,wifi_band,wifi_channel,wifi_radio," +
        "mobile_active,mobile_generation,mobile_provider,mobile_signal," +
        "local_ipv4,local_ipv6,gateway,dns_v4,dns_v6,mac,vpn_active,vpn_name,error";

    private static readonly object Gate = new();

    public static string TodayCheckFile(DateTime time) =>
        Path.Combine(AppPaths.LogsDirectory, $"checks-{time:yyyy-MM-dd}.csv");

    public static string TodayEventFile(DateTime time) =>
        Path.Combine(AppPaths.LogsDirectory, $"events-{time:yyyy-MM-dd}.log");

    public static void AppendCheck(CheckResult r)
    {
        lock (Gate)
        {
            try
            {
                AppPaths.EnsureInitialized();
                var path = TodayCheckFile(r.Timestamp);
                bool newFile = !File.Exists(path) || new FileInfo(path).Length == 0;

                using var writer = new StreamWriter(path, append: true, new UTF8Encoding(true));
                if (newFile)
                    writer.WriteLine(CheckHeader);

                var n = r.Network;
                var fields = new[]
                {
                    r.Timestamp.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                    r.Status.ToString(),
                    r.StatusDetail,
                    Num(r.LatencyMs),
                    r.PingOk ? "true" : "false",
                    r.TcpOk ? "true" : "false",
                    r.DnsOk ? "true" : "false",
                    Num(r.DnsMs),
                    Num(r.HttpStatus),
                    r.PublicIPv4 ?? "",
                    r.PublicIPv6 ?? "",
                    r.Geo?.Isp ?? "",
                    r.Geo?.Asn ?? "",
                    r.Geo?.Country ?? "",
                    r.Geo?.City ?? "",
                    r.Geo?.Region ?? "",
                    r.Geo?.Timezone ?? "",
                    n.NetworkType,
                    n.ConnectionKind,
                    n.AdapterName,
                    n.Ssid ?? "",
                    Num(n.SignalPercent),
                    n.WifiBand ?? "",
                    Num(n.WifiChannel),
                    n.WifiRadio ?? "",
                    n.MobileActive ? "true" : "false",
                    n.MobileGeneration ?? "",
                    n.MobileProvider ?? "",
                    Num(n.MobileSignalPercent),
                    string.Join("; ", n.Ipv4),
                    string.Join("; ", n.Ipv6),
                    string.Join("; ", n.Gateways),
                    string.Join("; ", n.DnsV4),
                    string.Join("; ", n.DnsV6),
                    n.MacAddress,
                    n.VpnActive ? "true" : "false",
                    n.VpnName ?? "",
                    r.Error ?? "",
                };

                writer.WriteLine(string.Join(",", fields.Select(Csv)));
            }
            catch
            {
                // Logging must never break the monitor.
            }
        }
    }

    public static string FormatCheckReport(CheckResult r)
    {
        var parts = new List<string> { $"status={r.Status}" };

        if (!string.IsNullOrWhiteSpace(r.StatusDetail))
            parts.Add(r.StatusDetail);

        parts.Add(r.PingOk ? "ping=OK" : "ping=failed");
        parts.Add(r.TcpOk ? "TCP=OK" : "TCP=failed");
        parts.Add(r.DnsOk
            ? r.DnsMs is long dnsMs
                ? $"DNS=OK ({dnsMs} ms)"
                : "DNS=OK"
            : "DNS=failed");

        if (r.LatencyMs is double latency)
            parts.Add($"latency={latency.ToString("0.#", CultureInfo.InvariantCulture)} ms");

        parts.Add(r.HttpStatus is int httpStatus ? $"HTTP={httpStatus}" : "HTTP=blocked");

        if (!string.IsNullOrWhiteSpace(r.Error))
            parts.Add($"error={r.Error}");

        return $"Check \u00b7 {string.Join(" \u00b7 ", parts)}";
    }

    public static void AppendEvent(DateTime time, string message)
    {
        lock (Gate)
        {
            try
            {
                AppPaths.EnsureInitialized();
                var path = TodayEventFile(time);
                File.AppendAllText(
                    path,
                    $"{time:yyyy-MM-dd HH:mm:ss} | {message}{Environment.NewLine}",
                    new UTF8Encoding(true));
            }
            catch
            {
                // ignored
            }
        }
    }

    public static TodaySummary ReadToday(int historyPoints)
    {
        var history = new List<CheckPoint>();
        int checks = 0, online = 0, limited = 0, offline = 0;
        double latencySum = 0;
        int latencyCount = 0;

        try
        {
            var path = TodayCheckFile(DateTime.Now);
            if (File.Exists(path))
            {
                foreach (var line in File.ReadLines(path))
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    var fields = ParseCsvLine(line);
                    if (fields.Count < 3) continue;
                    if (!TryParseTimestamp(fields[0], out var timestamp)) continue;
                    if (!Enum.TryParse<LinkStatus>(fields[1], ignoreCase: true, out var status)) continue;

                    double? latency = null;
                    if (fields.Count > 3 && double.TryParse(fields[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var ms))
                        latency = ms;

                    checks++;
                    switch (status)
                    {
                        case LinkStatus.Online: online++; break;
                        case LinkStatus.Limited: limited++; break;
                        case LinkStatus.Offline: offline++; break;
                    }

                    if (latency is double value)
                    {
                        latencySum += value;
                        latencyCount++;
                    }

                    history.Add(new CheckPoint(timestamp, status, latency));
                }
            }
        }
        catch
        {
            // Start with empty history.
        }

        if (history.Count > historyPoints)
            history = history.GetRange(history.Count - historyPoints, historyPoints);

        return new TodaySummary(history, checks, online, limited, offline, latencySum, latencyCount);
    }

    public static List<(DateTime Time, string Message)> ReadTodayEvents(int max)
    {
        var list = new List<(DateTime, string)>();
        try
        {
            var path = TodayEventFile(DateTime.Now);
            if (!File.Exists(path)) return list;

            foreach (var line in File.ReadLines(path))
            {
                int sep = line.IndexOf(" | ", StringComparison.Ordinal);
                if (sep < 0) continue;
                if (!TryParseTimestamp(line[..sep], out var time)) continue;
                list.Add((time, line[(sep + 3)..].Trim()));
            }
        }
        catch
        {
            // ignored
        }

        if (list.Count > max)
            list = list.GetRange(list.Count - max, max);

        return list;
    }

    public static void CleanupOldLogs(int retentionDays)
    {
        try
        {
            var cutoff = DateTime.Today.AddDays(-Math.Max(1, retentionDays));
            foreach (var pattern in new[] { "checks-*.csv", "events-*.log" })
            {
                foreach (var file in Directory.EnumerateFiles(AppPaths.LogsDirectory, pattern))
                {
                    var name = Path.GetFileNameWithoutExtension(file);
                    int dash = name.IndexOf('-');
                    if (dash < 0) continue;
                    if (DateTime.TryParseExact(name[(dash + 1)..], "yyyy-MM-dd",
                            CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) &&
                        date < cutoff)
                    {
                        File.Delete(file);
                    }
                }
            }
        }
        catch
        {
            // ignored
        }
    }

    public static int ClearLogs()
    {
        lock (Gate)
        {
            int deleted = 0;
            try
            {
                foreach (var pattern in new[] { "checks-*.csv", "events-*.log" })
                {
                    foreach (var file in Directory.EnumerateFiles(AppPaths.LogsDirectory, pattern))
                    {
                        try
                        {
                            File.Delete(file);
                            deleted++;
                        }
                        catch
                        {
                            // Skip files that are locked.
                        }
                    }
                }
            }
            catch
            {
                // ignored
            }

            return deleted;
        }
    }

    private static bool TryParseTimestamp(string value, out DateTime timestamp)
    {
        return DateTime.TryParseExact(value.Trim(), "yyyy-MM-dd HH:mm:ss",
                   CultureInfo.InvariantCulture, DateTimeStyles.None, out timestamp) ||
               DateTime.TryParse(value.Trim(), CultureInfo.InvariantCulture,
                   DateTimeStyles.None, out timestamp);
    }

    private static string Num(double? value) =>
        value.HasValue ? value.Value.ToString("0.##", CultureInfo.InvariantCulture) : "";

    private static string Num(long? value) =>
        value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : "";

    private static string Num(int? value) =>
        value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : "";

    private static string Csv(string? value)
    {
        value ??= "";
        if (value.Length == 0) return "";
        bool needsQuotes = value.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0;
        return needsQuotes ? $"\"{value.Replace("\"", "\"\"")}\"" : value;
    }

    public static List<string> ParseCsvLine(string line)
    {
        var result = new List<string>();
        var sb = new StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < line.Length && line[i + 1] == '"')
                    {
                        sb.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    sb.Append(c);
                }
            }
            else
            {
                if (c == '"') inQuotes = true;
                else if (c == ',')
                {
                    result.Add(sb.ToString());
                    sb.Clear();
                }
                else sb.Append(c);
            }
        }

        result.Add(sb.ToString());
        return result;
    }
}
