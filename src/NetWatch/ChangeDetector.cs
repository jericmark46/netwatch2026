namespace NetWatch;

internal static class ChangeDetector
{
    public static List<string> Compare(CheckResult? previous, CheckResult current)
    {
        var changes = new List<string>();

        if (previous is null)
        {
            changes.Add($"Initial check: {Friendly(current.Status)} \u00b7 {current.StatusDetail}");
            return changes;
        }

        if (previous.Status != current.Status)
        {
            changes.Add($"Status changed: {Friendly(previous.Status)} \u2192 {Friendly(current.Status)} " +
                        $"({current.StatusDetail})");
        }

        if (Changed(previous.PublicIPv4, current.PublicIPv4))
        {
            changes.Add(previous.PublicIPv4 is null
                ? $"Public IPv4: {current.PublicIPv4}"
                : $"Public IPv4 changed: {previous.PublicIPv4} \u2192 {current.PublicIPv4}");
        }

        if (Changed(previous.PublicIPv6, current.PublicIPv6))
        {
            changes.Add(previous.PublicIPv6 is null
                ? $"Public IPv6: {current.PublicIPv6}"
                : $"Public IPv6 changed: {previous.PublicIPv6} \u2192 {current.PublicIPv6}");
        }

        var oldGeo = previous.Geo;
        var newGeo = current.Geo;
        if (newGeo is not null && !string.Equals(oldGeo?.Isp, newGeo.Isp, StringComparison.OrdinalIgnoreCase))
        {
            changes.Add(oldGeo is null || string.IsNullOrWhiteSpace(oldGeo.Isp)
                ? $"ISP: {newGeo.Isp} {newGeo.Asn}".Trim()
                : $"ISP changed: {oldGeo.Isp} \u2192 {newGeo.Isp} {newGeo.Asn}".Trim());
        }

        var oldNet = previous.Network;
        var newNet = current.Network;
        if (!string.Equals(oldNet.NetworkLabel, newNet.NetworkLabel, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(oldNet.AdapterName, newNet.AdapterName, StringComparison.OrdinalIgnoreCase))
        {
            changes.Add($"Network changed: {oldNet.NetworkLabel} \u2192 {newNet.NetworkLabel}");
        }

        if (oldNet.VpnActive != newNet.VpnActive)
            changes.Add(newNet.VpnActive ? "VPN connected" : "VPN disconnected");

        if (!oldNet.DnsV4.SequenceEqual(newNet.DnsV4) && oldNet.DnsV4.Count > 0)
        {
            changes.Add($"IPv4 DNS changed: {Join(oldNet.DnsV4)} \u2192 {Join(newNet.DnsV4)}");
        }

        if (!oldNet.DnsV6.SequenceEqual(newNet.DnsV6) && oldNet.DnsV6.Count > 0)
        {
            changes.Add($"IPv6 DNS changed: {Join(oldNet.DnsV6)} \u2192 {Join(newNet.DnsV6)}");
        }

        if (!oldNet.Ipv4.SequenceEqual(newNet.Ipv4) &&
            oldNet.Ipv4.Count > 0 && !oldNet.Ipv4.Contains("none"))
        {
            changes.Add($"Local IPv4 changed: {Join(oldNet.Ipv4)} \u2192 {Join(newNet.Ipv4)}");
        }

        if (!oldNet.Gateways.SequenceEqual(newNet.Gateways) && oldNet.Gateways.Count > 0)
        {
            changes.Add($"Gateway changed: {Join(oldNet.Gateways)} \u2192 {Join(newNet.Gateways)}");
        }

        return changes;
    }

    private static bool Changed(string? oldValue, string? newValue) =>
        !string.IsNullOrWhiteSpace(newValue) &&
        !string.Equals(oldValue, newValue, StringComparison.OrdinalIgnoreCase);

    private static string Join(IReadOnlyList<string> values) =>
        values.Count == 0 ? "none" : string.Join(", ", values);

    private static string Friendly(LinkStatus status) => status switch
    {
        LinkStatus.Online => "Online",
        LinkStatus.Limited => "Limited",
        LinkStatus.Offline => "Offline",
        LinkStatus.Checking => "Checking",
        _ => "Unknown",
    };
}
