namespace NetWatch;

public enum LinkStatus
{
    Unknown,
    Checking,
    Online,
    Limited,
    Offline,
}

public sealed record CheckPoint(DateTime Time, LinkStatus Status, double? LatencyMs);

public sealed class NetworkSnapshot
{
    public string NetworkType { get; set; } = "\u2014";
    public string ConnectionKind { get; set; } = "\u2014";
    public string AdapterName { get; set; } = "\u2014";
    public string AdapterDescription { get; set; } = "";
    public string MacAddress { get; set; } = "\u2014";
    public string? Ssid { get; set; }
    public int? SignalPercent { get; set; }
    public string? WifiBand { get; set; }
    public int? WifiChannel { get; set; }
    public string? WifiRadio { get; set; }
    public string? WifiAuthentication { get; set; }
    public bool MobileActive { get; set; }
    public string? MobileGeneration { get; set; }
    public string? MobileProvider { get; set; }
    public int? MobileSignalPercent { get; set; }
    public double? SpeedMbps { get; set; }
    public bool DhcpEnabled { get; set; }
    public bool VpnActive { get; set; }
    public string? VpnName { get; set; }
    public int ActiveAdapterCount { get; set; }
    public List<string> Ipv4 { get; } = new();
    public List<string> Ipv6 { get; } = new();
    public List<string> Gateways { get; } = new();
    public List<string> DnsV4 { get; } = new();
    public List<string> DnsV6 { get; } = new();

    public string NetworkLabel =>
        ConnectionKind == "Wi-Fi" && !string.IsNullOrWhiteSpace(Ssid)
            ? $"Wi-Fi \u00b7 {Ssid}"
            : ConnectionKind;
}

public sealed record GeoInfo(
    string Isp,
    string Asn,
    string City,
    string Region,
    string Country,
    string Timezone)
{
    public string Location
    {
        get
        {
            var parts = new[] { City, Region, Country }
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.OrdinalIgnoreCase);
            return string.Join(", ", parts);
        }
    }
}

public sealed class CheckResult
{
    public DateTime Timestamp { get; init; } = DateTime.Now;
    public LinkStatus Status { get; init; }
    public string StatusDetail { get; init; } = "";
    public double? LatencyMs { get; init; }
    public bool PingOk { get; init; }
    public bool TcpOk { get; init; }
    public bool DnsOk { get; init; }
    public long? DnsMs { get; init; }
    public int? HttpStatus { get; init; }
    public string? PublicIPv4 { get; init; }
    public string? PublicIPv6 { get; init; }
    public GeoInfo? Geo { get; init; }
    public bool PublicStale { get; init; }
    public NetworkSnapshot Network { get; init; } = new();
    public string? Error { get; init; }
}

public sealed class SessionStats
{
    public DateTime StartedAt { get; } = DateTime.Now;
    public int ChecksToday { get; set; }
    public int OnlineToday { get; set; }
    public int LimitedToday { get; set; }
    public int OfflineToday { get; set; }
    public int SessionChecks { get; set; }
    public double LatencySum { get; private set; }
    public int LatencyCount { get; private set; }
    public double? AverageLatency => LatencyCount == 0 ? null : LatencySum / LatencyCount;

    public double UptimePercent
    {
        get
        {
            int reachable = OnlineToday + LimitedToday;
            return ChecksToday == 0 ? 0 : reachable * 100.0 / ChecksToday;
        }
    }

    public void SeedFromToday(int checks, int online, int limited, int offline, double latencySum, int latencyCount)
    {
        ChecksToday = checks;
        OnlineToday = online;
        LimitedToday = limited;
        OfflineToday = offline;
        LatencySum = latencySum;
        LatencyCount = latencyCount;
    }

    public void ResetToday()
    {
        ChecksToday = 0;
        OnlineToday = 0;
        LimitedToday = 0;
        OfflineToday = 0;
        SessionChecks = 0;
        LatencySum = 0;
        LatencyCount = 0;
    }

    public void Record(CheckResult result)
    {
        ChecksToday++;
        SessionChecks++;

        switch (result.Status)
        {
            case LinkStatus.Online: OnlineToday++; break;
            case LinkStatus.Limited: LimitedToday++; break;
            case LinkStatus.Offline: OfflineToday++; break;
        }

        if (result.LatencyMs is double ms)
        {
            LatencySum += ms;
            LatencyCount++;
        }
    }
}
