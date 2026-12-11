using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace NetWatch;

internal readonly record struct PingOutcome(bool Success, double? LatencyMs, string? Error);
internal readonly record struct TcpOutcome(bool Success, double? LatencyMs, string? Error);
internal readonly record struct DnsOutcome(bool Success, double? LatencyMs, string? Error);
internal readonly record struct HttpOutcome(bool? Full, int? Status, string Detail, string? Error);

internal static class Probe
{
    public static async Task<PingOutcome> PingAsync(string host, int timeoutMs, CancellationToken ct)
    {
        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(host, timeoutMs).WaitAsync(ct).ConfigureAwait(false);
            return reply.Status == IPStatus.Success
                ? new PingOutcome(true, reply.RoundtripTime, null)
                : new PingOutcome(false, null, reply.Status.ToString());
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new PingOutcome(false, null, ex.GetType().Name);
        }
    }

    public static async Task<TcpOutcome> TcpAsync(string host, int port, int timeoutMs, CancellationToken ct)
    {
        try
        {
            if (!IPAddress.TryParse(host, out var address))
                return new TcpOutcome(false, null, "Invalid IP");

            using var client = new TcpClient(address.AddressFamily);
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(timeoutMs);

            var stopwatch = Stopwatch.StartNew();
            await client.ConnectAsync(address, port, timeoutCts.Token).ConfigureAwait(false);
            stopwatch.Stop();
            return new TcpOutcome(true, stopwatch.Elapsed.TotalMilliseconds, null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new TcpOutcome(false, null, ex.GetType().Name);
        }
    }

    public static async Task<DnsOutcome> DnsAsync(string host, int timeoutMs, CancellationToken ct)
    {
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(timeoutMs);

            var stopwatch = Stopwatch.StartNew();
            var addresses = await Dns.GetHostAddressesAsync(host, timeoutCts.Token).ConfigureAwait(false);
            stopwatch.Stop();

            return addresses.Length > 0
                ? new DnsOutcome(true, stopwatch.Elapsed.TotalMilliseconds, null)
                : new DnsOutcome(false, null, "No records");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new DnsOutcome(false, null, ex.GetType().Name);
        }
    }

    public static async Task<HttpOutcome> HttpProbeAsync(HttpClient client, string url, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(6));

            using var response = await client
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);

            int status = (int)response.StatusCode;

            if (status == 204)
                return new HttpOutcome(true, status, "Full internet access", null);

            if (status is >= 300 and < 400)
                return new HttpOutcome(false, status, "Captive portal redirect", null);

            if (response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
                bool microsoftProbe = body.TrimStart()
                    .StartsWith("Microsoft Connect Test", StringComparison.OrdinalIgnoreCase);

                return microsoftProbe
                    ? new HttpOutcome(true, status, "Full internet access", null)
                    : new HttpOutcome(false, status, "Unexpected probe response (possible captive portal)", null);
            }

            return new HttpOutcome(false, status, $"HTTP {status}", null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new HttpOutcome(null, null, "HTTP probe failed", ex.GetType().Name);
        }
    }

    public static async Task<string?> GetStringAsync(HttpClient client, string url, CancellationToken ct)
    {
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(6));

            using var response = await client.GetAsync(url, timeoutCts.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;

            var text = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
            return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return null;
        }
    }
}
