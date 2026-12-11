using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text.Json;

namespace NetWatch;

internal sealed class MonitorEngine : IDisposable
{
    private readonly Settings _settings;
    private readonly HttpClient _http;
    private readonly WlanCache _wlanCache = new();
    private readonly MbnCache _mbnCache = new();

    private string? _cachedV4;
    private DateTime _cachedV4At = DateTime.MinValue;
    private string? _cachedV6;
    private DateTime _cachedV6At = DateTime.MinValue;

    private GeoInfo? _geo;
    private string? _geoIp;
    private DateTime _geoAt = DateTime.MinValue;

    private string? _lastKnownV4;
    private string? _lastKnownV6;

    private static readonly TimeSpan IpCacheTtl = TimeSpan.FromSeconds(60);

    public MonitorEngine(Settings settings)
    {
        _settings = settings;

        var handler = new SocketsHttpHandler
        {
            ConnectTimeout = TimeSpan.FromSeconds(5),
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            AutomaticDecompression = DecompressionMethods.All,
        };

        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(8) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("NetWatch/1.0");
    }

    public async Task<CheckResult> RunAsync(CancellationToken ct)
    {
        var snapshot = NetworkInfo.Capture(_wlanCache, _mbnCache);

        var pingTargets = _settings.PingTargets
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Take(3)
            .ToArray();

        if (pingTargets.Length == 0)
            pingTargets = new[] { "1.1.1.1", "8.8.8.8" };

        var pingTask = Task.WhenAll(pingTargets.Select(t => Probe.PingAsync(t, 1300, ct)));
        var tcpTask = Probe.TcpAsync("1.1.1.1", 443, 2500, ct);
        var dnsTask = Probe.DnsAsync("www.msftconnecttest.com", 3000, ct);
        var httpTask = Probe.HttpProbeAsync(_http, _settings.HttpProbeUrl, ct);

        var pings = await pingTask.ConfigureAwait(false);
        var tcp = await tcpTask.ConfigureAwait(false);
        var dns = await dnsTask.ConfigureAwait(false);
        var http = await httpTask.ConfigureAwait(false);

        // Some networks block the Google 204 endpoint; retry with Microsoft's probe.
        if (http.Full != true && http.Status == null)
        {
            var fallback = await Probe
                .HttpProbeAsync(_http, "https://www.msftconnecttest.com/connecttest.txt", ct)
                .ConfigureAwait(false);

            if (fallback.Full == true)
                http = fallback with { Detail = "Full internet access \u00b7 secondary probe" };
        }

        bool pingOk = pings.Any(p => p.Success);
        bool tcpOk = tcp.Success;
        double? latency = pings
            .Where(p => p.Success && p.LatencyMs.HasValue)
            .Select(p => p.LatencyMs)
            .Min();
        latency ??= tcp.LatencyMs;

        LinkStatus status;
        string detail;

        if (http.Full == true)
        {
            status = LinkStatus.Online;
            detail = "Full internet access";
        }
        else if (http.Status is not null)
        {
            status = tcpOk || pingOk ? LinkStatus.Limited : LinkStatus.Offline;
            detail = http.Detail;
        }
        else if (tcpOk || pingOk)
        {
            status = LinkStatus.Online;
            detail = "Internet reachable \u00b7 HTTP probe blocked";
        }
        else
        {
            status = LinkStatus.Offline;
            detail = dns.Success ? "DNS resolves but no internet route" : "No internet access";
        }

        string? publicV4 = null;
        string? publicV6 = null;
        GeoInfo? geo = null;
        bool stale = false;

        if (status != LinkStatus.Offline)
        {
            var v4Task = GetPublicV4Async(ct);
            var v6Task = GetPublicV6Async(ct);

            publicV4 = await v4Task.ConfigureAwait(false);
            publicV6 = await v6Task.ConfigureAwait(false);

            if (publicV4 is not null)
                geo = await GetGeoAsync(publicV4, ct).ConfigureAwait(false);
        }

        if (status == LinkStatus.Offline || publicV4 is null)
        {
            if (_lastKnownV4 is not null || _lastKnownV6 is not null)
            {
                publicV4 ??= _lastKnownV4;
                publicV6 ??= _lastKnownV6;
                stale = true;

                if (_geo is not null && _geoIp == publicV4)
                    geo ??= _geo;
            }
        }

        if (publicV4 is not null)
            _lastKnownV4 = publicV4;
        if (publicV6 is not null)
            _lastKnownV6 = publicV6;

        string? error = status == LinkStatus.Offline
            ? FirstError(http.Error, tcp.Error, pings.FirstOrDefault(p => !p.Success).Error, dns.Error)
            : null;

        return new CheckResult
        {
            Timestamp = DateTime.Now,
            Status = status,
            StatusDetail = detail,
            LatencyMs = latency,
            PingOk = pingOk,
            TcpOk = tcpOk,
            DnsOk = dns.Success,
            DnsMs = dns.LatencyMs is double dnsMs ? (long)Math.Round(dnsMs) : null,
            HttpStatus = http.Status,
            PublicIPv4 = publicV4,
            PublicIPv6 = publicV6,
            Geo = geo,
            PublicStale = stale,
            Network = snapshot,
            Error = error,
        };
    }

    private async Task<string?> GetPublicV4Async(CancellationToken ct)
    {
        if (_cachedV4 is not null && DateTime.UtcNow - _cachedV4At < IpCacheTtl)
            return _cachedV4;

        var ip = await FetchIpAsync(
            new[]
            {
                "https://api4.ipify.org?format=json",
                "https://ipv4.icanhazip.com",
                "https://api.ipify.org?format=json",
            },
            AddressFamily.InterNetwork,
            ct).ConfigureAwait(false);

        if (ip is not null)
        {
            _cachedV4 = ip;
            _cachedV4At = DateTime.UtcNow;
            return ip;
        }

        return _cachedV4;
    }

    private async Task<string?> GetPublicV6Async(CancellationToken ct)
    {
        if (_cachedV6 is not null && DateTime.UtcNow - _cachedV6At < IpCacheTtl)
            return _cachedV6;

        var ip = await FetchIpAsync(
            new[]
            {
                "https://api6.ipify.org?format=json",
                "https://ipv6.icanhazip.com",
                "https://v6.ident.me",
            },
            AddressFamily.InterNetworkV6,
            ct).ConfigureAwait(false);

        if (ip is not null)
        {
            _cachedV6 = ip;
            _cachedV6At = DateTime.UtcNow;
            return ip;
        }

        return _cachedV6;
    }

    private async Task<string?> FetchIpAsync(IEnumerable<string> urls, AddressFamily family, CancellationToken ct)
    {
        foreach (var url in urls)
        {
            ct.ThrowIfCancellationRequested();
            var text = await Probe.GetStringAsync(_http, url, ct).ConfigureAwait(false);
            if (text is null) continue;

            if (text.StartsWith('{'))
            {
                try
                {
                    using var doc = JsonDocument.Parse(text);
                    if (doc.RootElement.TryGetProperty("ip", out var ipElement) &&
                        ipElement.ValueKind == JsonValueKind.String)
                    {
                        text = ipElement.GetString() ?? "";
                    }
                }
                catch
                {
                    // Not JSON after all; try plain-text parsing below.
                }
            }

            text = text.Trim().Trim('"');
            if (IPAddress.TryParse(text, out var address) && address.AddressFamily == family)
                return address.ToString();
        }

        return null;
    }

    private async Task<GeoInfo?> GetGeoAsync(string ip, CancellationToken ct)
    {
        var ttl = TimeSpan.FromMinutes(_settings.GeoCacheMinutes);
        if (_geo is not null && _geoIp == ip && DateTime.UtcNow - _geoAt < ttl)
            return _geo;

        var geo = await FetchGeoAsync(ip, ct).ConfigureAwait(false);
        if (geo is not null)
        {
            _geo = geo;
            _geoIp = ip;
            _geoAt = DateTime.UtcNow;
            return geo;
        }

        return _geoIp == ip ? _geo : null;
    }

    private async Task<GeoInfo?> FetchGeoAsync(string ip, CancellationToken ct)
    {
        var infoJson = await Probe
            .GetStringAsync(_http, $"https://ipinfo.io/{ip}/json", ct)
            .ConfigureAwait(false);

        if (!string.IsNullOrWhiteSpace(infoJson))
        {
            try
            {
                using var doc = JsonDocument.Parse(infoJson);
                var root = doc.RootElement;

                var org = GetString(root, "org");
                var (isp, asn) = SplitOrg(org);
                var city = GetString(root, "city");
                var region = GetString(root, "region");
                var country = GetString(root, "country");
                var timezone = GetString(root, "timezone");

                if (!string.IsNullOrWhiteSpace(isp) || !string.IsNullOrWhiteSpace(asn))
                    return new GeoInfo(isp, asn, city, region, country, timezone);
            }
            catch
            {
                // Fall through to the secondary provider.
            }
        }

        var fallbackJson = await Probe
            .GetStringAsync(_http, $"https://ipapi.co/{ip}/json/", ct)
            .ConfigureAwait(false);

        if (!string.IsNullOrWhiteSpace(fallbackJson))
        {
            try
            {
                using var doc = JsonDocument.Parse(fallbackJson);
                var root = doc.RootElement;

                if (root.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.True)
                    return null;

                var org = GetString(root, "org");
                var asn = GetString(root, "asn");
                var (isp, parsedAsn) = SplitOrg(org);

                if (string.IsNullOrWhiteSpace(asn)) asn = parsedAsn;
                if (string.IsNullOrWhiteSpace(isp)) isp = org;

                var city = GetString(root, "city");
                var region = GetString(root, "region");
                var country = GetString(root, "country_name");
                var timezone = GetString(root, "timezone");

                if (!string.IsNullOrWhiteSpace(isp) || !string.IsNullOrWhiteSpace(asn))
                    return new GeoInfo(isp, asn, city, region, country, timezone);
            }
            catch
            {
                // Give up for this check; cached values may be used.
            }
        }

        return null;
    }

    private static (string Isp, string Asn) SplitOrg(string org)
    {
        if (string.IsNullOrWhiteSpace(org)) return ("", "");

        var parts = org.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 2 && parts[0].StartsWith("AS", StringComparison.OrdinalIgnoreCase) &&
            parts[0][2..].All(char.IsDigit))
        {
            return (parts[1].Trim(), parts[0].ToUpperInvariant());
        }

        return (org.Trim(), "");
    }

    private static string GetString(JsonElement element, string property)
    {
        return element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";
    }

    private static string? FirstError(params string?[] errors) =>
        errors.FirstOrDefault(e => !string.IsNullOrWhiteSpace(e));

    public void Dispose() => _http.Dispose();
}
