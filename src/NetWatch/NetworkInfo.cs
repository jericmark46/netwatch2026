using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace NetWatch;

internal sealed record WlanInfo(
    string? Ssid,
    int? SignalPercent,
    string? RadioType,
    string? Band,
    int? Channel,
    string? Authentication,
    string? State);

internal sealed class WlanCache
{
    private readonly object _gate = new();
    private DateTime _fetchedAt = DateTime.MinValue;
    private WlanInfo? _value;
    private static readonly TimeSpan Ttl = TimeSpan.FromSeconds(60);

    public WlanInfo? Get(bool force = false)
    {
        lock (_gate)
        {
            if (!force && DateTime.UtcNow - _fetchedAt < Ttl)
                return _value;

            _value = ReadFromNetsh();
            _fetchedAt = DateTime.UtcNow;
            return _value;
        }
    }

    private static WlanInfo? ReadFromNetsh()
    {
        try
        {
            var psi = new ProcessStartInfo("netsh", "wlan show interfaces")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            using var process = Process.Start(psi);
            if (process == null) return null;

            string output = process.StandardOutput.ReadToEnd();
            process.WaitForExit(3000);

            var blocks = new List<Dictionary<string, string>>();
            Dictionary<string, string>? current = null;

            foreach (var rawLine in output.Split('\n'))
            {
                var line = rawLine.TrimEnd('\r');
                var match = Regex.Match(line, @"^\s*([^:]+?)\s*:\s*(.*)$");
                if (!match.Success) continue;

                string key = match.Groups[1].Value.Trim();
                string value = match.Groups[2].Value.Trim();

                if (key.Equals("Name", StringComparison.OrdinalIgnoreCase))
                {
                    current = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    blocks.Add(current);
                }

                current ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                current[key] = value;
            }

            Dictionary<string, string>? best = null;
            foreach (var block in blocks)
            {
                if (!block.ContainsKey("SSID")) continue;

                bool connected = block.TryGetValue("State", out var state) &&
                                 state.Equals("connected", StringComparison.OrdinalIgnoreCase);

                if (connected)
                {
                    best = block;
                    break;
                }

                best ??= block;
            }

            if (best is null) return null;

            int? signal = null;
            if (best.TryGetValue("Signal", out var signalText))
            {
                var digits = new string(signalText.Where(char.IsDigit).ToArray());
                if (int.TryParse(digits, out int percent))
                    signal = Math.Clamp(percent, 0, 100);
            }

            int? channel = null;
            if (best.TryGetValue("Channel", out var channelText) &&
                int.TryParse(new string(channelText.Where(char.IsDigit).ToArray()), out int channelValue))
            {
                channel = channelValue;
            }

            best.TryGetValue("SSID", out var ssid);
            best.TryGetValue("Radio type", out var radio);
            best.TryGetValue("Band", out var band);
            best.TryGetValue("Authentication", out var authentication);
            best.TryGetValue("State", out var stateValue);

            return new WlanInfo(
                string.IsNullOrWhiteSpace(ssid) ? null : ssid,
                signal,
                string.IsNullOrWhiteSpace(radio) ? null : radio,
                string.IsNullOrWhiteSpace(band) ? null : band,
                channel,
                string.IsNullOrWhiteSpace(authentication) ? null : authentication,
                stateValue);
        }
        catch
        {
            return null;
        }
    }
}

internal sealed record MbnInfo(string? Provider, int? SignalPercent, string? Generation, string? State);

internal sealed class MbnCache
{
    private readonly object _gate = new();
    private DateTime _fetchedAt = DateTime.MinValue;
    private MbnInfo? _value;
    private static readonly TimeSpan Ttl = TimeSpan.FromSeconds(120);

    public MbnInfo? Get(bool force = false)
    {
        lock (_gate)
        {
            if (!force && DateTime.UtcNow - _fetchedAt < Ttl)
                return _value;

            _value = ReadFromNetsh();
            _fetchedAt = DateTime.UtcNow;
            return _value;
        }
    }

    private static MbnInfo? ReadFromNetsh()
    {
        try
        {
            var psi = new ProcessStartInfo("netsh", "mbn show interfaces")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            using var process = Process.Start(psi);
            if (process == null) return null;

            string output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
            process.WaitForExit(4000);

            if (output.Contains("not running", StringComparison.OrdinalIgnoreCase) ||
                output.Contains("not available", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            string? provider = null;
            string? state = null;
            string? dataClass = null;
            string? radioType = null;
            string? description = null;
            string? name = null;
            int? signal = null;

            foreach (var rawLine in output.Split('\n'))
            {
                var line = rawLine.TrimEnd('\r');
                var match = Regex.Match(line, @"^\s*([^:]+?)\s*:\s*(.*)$");
                if (!match.Success) continue;

                string key = match.Groups[1].Value.Trim();
                string value = match.Groups[2].Value.Trim();

                if (key.Equals("Provider Name", StringComparison.OrdinalIgnoreCase)) provider = value;
                else if (key.Equals("State", StringComparison.OrdinalIgnoreCase)) state = value;
                else if (key.Equals("Data Class", StringComparison.OrdinalIgnoreCase)) dataClass = value;
                else if (key.Equals("Radio Type", StringComparison.OrdinalIgnoreCase)) radioType = value;
                else if (key.Equals("Description", StringComparison.OrdinalIgnoreCase)) description = value;
                else if (key.Equals("Name", StringComparison.OrdinalIgnoreCase)) name = value;
                else if (key.Equals("Signal", StringComparison.OrdinalIgnoreCase))
                {
                    var digits = new string(value.Where(char.IsDigit).ToArray());
                    if (int.TryParse(digits, out int percent))
                        signal = Math.Clamp(percent, 0, 100);
                }
            }

            if (provider is null && state is null && name is null && description is null)
                return null;

            string generationText = string.Join(" ", new[] { dataClass, radioType, name, description });
            string? generation = NetworkInfo.ExtractGeneration(generationText);

            return new MbnInfo(provider, signal, generation, state);
        }
        catch
        {
            return null;
        }
    }
}

internal static class NetworkInfo
{
    private static readonly string[] VpnHints =
    {
        "vpn", "wireguard", "openvpn", "wintun", "tap-", "tun", "tailscale", "zerotier",
        "nordlynx", "proton", "anyconnect", "globalprotect", "forticlient", "softether",
        "hamachi", "radmin", "warp", "pptp", "l2tp", "sstp", "ikev2", "ipsec",
    };

    private static readonly string[] UsbTetherHints =
    {
        "rndis", "remote ndis", "usb tether", "tethering", "pdanet", "easytether",
        "gnirehtet", "apple mobile device ethernet", "android", "iphone",
    };

    public static NetworkSnapshot Capture(WlanCache wlanCache, MbnCache mbnCache)
    {
        var snapshot = new NetworkSnapshot();
        var candidates = new List<(NetworkInterface Nic, IPInterfaceProperties Props, bool HasGateway, int Score)>();

        try
        {
            var all = NetworkInterface.GetAllNetworkInterfaces();

            foreach (var adapter in all)
            {
                try
                {
                    if (adapter.OperationalStatus != OperationalStatus.Up) continue;
                    if (!IsVpnAdapter(adapter)) continue;

                    snapshot.VpnActive = true;
                    snapshot.VpnName ??= adapter.Name;
                }
                catch
                {
                    // ignored
                }
            }

            foreach (var candidate in all)
            {
                try
                {
                    if (candidate.OperationalStatus != OperationalStatus.Up) continue;
                    if (candidate.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                        continue;

                    var props = candidate.GetIPProperties();
                    var unicast = SafeUnicast(props);
                    bool hasGateway = SafeGateways(props).Any(g =>
                        !g.Address.Equals(IPAddress.Any) && !g.Address.Equals(IPAddress.IPv6Any));
                    bool hasUsableV4 = unicast.Any(u =>
                        u.Address.AddressFamily == AddressFamily.InterNetwork &&
                        !IPAddress.IsLoopback(u.Address) &&
                        !u.Address.ToString().StartsWith("169.254.", StringComparison.Ordinal));

                    if (!hasGateway && !hasUsableV4) continue;

                    int score = 0;
                    if (hasGateway) score += 100;
                    if (hasUsableV4) score += 30;
                    if (hasGateway && unicast.Any(u => u.Address.AddressFamily == AddressFamily.InterNetwork))
                        score += 20;
                    if (candidate.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet)
                        score += 3;
                    if (candidate.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
                        score += 2;
                    if (candidate.Speed > 0)
                        score += (int)Math.Min(10, candidate.Speed / 100_000_000);

                    candidates.Add((candidate, props, hasGateway, score));
                }
                catch
                {
                    // Skip adapters that throw (disconnected virtual adapters do this).
                }
            }
        }
        catch
        {
            // ignored
        }

        snapshot.ActiveAdapterCount = Math.Max(1, candidates.Count(c => c.HasGateway));

        var primary = candidates.OrderByDescending(c => c.Score).FirstOrDefault();
        if (primary.Nic == null)
        {
            snapshot.NetworkType = "Disconnected";
            snapshot.ConnectionKind = "Disconnected";
            return snapshot;
        }

        var nic = primary.Nic;
        var properties = primary.Props;

        snapshot.NetworkType = FriendlyType(nic.NetworkInterfaceType);
        snapshot.ConnectionKind = ClassifyConnection(nic);
        snapshot.AdapterName = nic.Name;
        snapshot.AdapterDescription = nic.Description;
        snapshot.MacAddress = FormatMac(nic.GetPhysicalAddress());
        snapshot.SpeedMbps = nic.Speed > 0 ? Math.Round(nic.Speed / 1_000_000.0, 1) : null;

        try
        {
            var ipv4Props = properties.GetIPv4Properties();
            snapshot.DhcpEnabled = ipv4Props?.IsDhcpEnabled ?? false;
        }
        catch
        {
            snapshot.DhcpEnabled = false;
        }

        try
        {
            foreach (var address in SafeUnicast(properties))
            {
                var ip = address.Address;
                if (IPAddress.IsLoopback(ip)) continue;

                if (ip.AddressFamily == AddressFamily.InterNetwork)
                {
                    if (!snapshot.Ipv4.Contains(ip.ToString()))
                        snapshot.Ipv4.Add(ip.ToString());
                }
                else if (ip.AddressFamily == AddressFamily.InterNetworkV6)
                {
                    if (!ip.IsIPv6LinkLocal && !ip.IsIPv6Multicast && !ip.IsIPv6SiteLocal)
                    {
                        if (!snapshot.Ipv6.Contains(ip.ToString()))
                            snapshot.Ipv6.Add(ip.ToString());
                    }
                }
            }

            if (snapshot.Ipv6.Count == 0)
            {
                foreach (var address in SafeUnicast(properties))
                {
                    if (address.Address.AddressFamily == AddressFamily.InterNetworkV6 &&
                        !address.Address.IsIPv6Multicast &&
                        !snapshot.Ipv6.Contains(address.Address.ToString()))
                    {
                        snapshot.Ipv6.Add(address.Address.ToString());
                    }
                }
            }

            foreach (var gateway in SafeGateways(properties))
            {
                if (gateway.Address.Equals(IPAddress.Any) || gateway.Address.Equals(IPAddress.IPv6Any))
                    continue;
                var text = gateway.Address.ToString();
                if (!snapshot.Gateways.Contains(text))
                    snapshot.Gateways.Add(text);
            }
        }
        catch
        {
            // ignored
        }

        snapshot.DnsV4.AddRange(ReadDnsServers(nic.Id, "Tcpip", AddressFamily.InterNetwork));
        snapshot.DnsV6.AddRange(ReadDnsServers(nic.Id, "Tcpip6", AddressFamily.InterNetworkV6));

        bool isWifi = nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
        if (isWifi)
        {
            var wlan = wlanCache.Get();
            if (wlan is not null)
            {
                snapshot.Ssid = wlan.Ssid;
                snapshot.SignalPercent = wlan.SignalPercent;
                snapshot.WifiRadio = wlan.RadioType;
                snapshot.WifiBand = wlan.Band;
                snapshot.WifiChannel = wlan.Channel;
                snapshot.WifiAuthentication = wlan.Authentication;
            }
        }

        bool isMobile = nic.NetworkInterfaceType is NetworkInterfaceType.Wwanpp or NetworkInterfaceType.Wwanpp2;
        bool isTethering = snapshot.ConnectionKind is "USB tethering" or "Bluetooth tethering";

        if (isMobile || isTethering)
        {
            snapshot.MobileActive = true;
            var mbn = mbnCache.Get();

            if (isMobile && mbn is not null)
            {
                snapshot.MobileProvider = mbn.Provider;
                snapshot.MobileSignalPercent = mbn.SignalPercent;
                snapshot.MobileGeneration = mbn.Generation;
            }

            snapshot.MobileGeneration ??=
                ExtractGeneration($"{nic.Description} {nic.Name}") ??
                (isTethering ? "Unknown (on phone)" : "Unknown");
        }

        if (snapshot.Ipv4.Count == 0)
            snapshot.Ipv4.Add("none");

        return snapshot;
    }

    public static string? ExtractGeneration(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;

        var upper = text.ToUpperInvariant();
        if (upper.Contains("5G")) return "5G";
        if (upper.Contains("LTE") || upper.Contains("4G")) return "4G LTE";
        if (upper.Contains("HSPA") || upper.Contains("UMTS") || upper.Contains("3G")) return "3G";
        if (upper.Contains("EDGE") || upper.Contains("GPRS") || upper.Contains("2G")) return "2G";
        return null;
    }

    private static bool IsVpnAdapter(NetworkInterface nic)
    {
        string text = $"{nic.Name} {nic.Description}".ToLowerInvariant();

        if (text.Contains("teredo") || text.Contains("isatap") || text.Contains("6to4") ||
            text.Contains("ipv6 transition") || text.Contains("wi-fi direct"))
        {
            return false;
        }

        if (VpnHints.Any(text.Contains))
            return true;

        if (nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
        {
            try
            {
                return nic.GetIPProperties().UnicastAddresses
                    .Any(a => a.Address.AddressFamily == AddressFamily.InterNetwork);
            }
            catch
            {
                return false;
            }
        }

        return false;
    }

    private static string ClassifyConnection(NetworkInterface nic)
    {
        string text = $"{nic.Name} {nic.Description}".ToLowerInvariant();

        if (UsbTetherHints.Any(text.Contains))
            return "USB tethering";

        if (nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
            return "Wi-Fi";

        if (text.Contains("bluetooth"))
            return "Bluetooth tethering";

        if (nic.NetworkInterfaceType is NetworkInterfaceType.Wwanpp or NetworkInterfaceType.Wwanpp2)
            return "Mobile broadband";

        if (nic.NetworkInterfaceType == NetworkInterfaceType.Ppp)
            return "PPP / Dial-up";

        if (text.Contains("virtual") || text.Contains("hyper-v") || text.Contains("vmware") ||
            text.Contains("virtualbox") || text.Contains("vethernet"))
        {
            return "Virtual Ethernet";
        }

        return "Ethernet";
    }

    private static string FriendlyType(NetworkInterfaceType type) => type switch
    {
        NetworkInterfaceType.Wireless80211 => "Wi-Fi",
        NetworkInterfaceType.Ethernet => "Ethernet",
        NetworkInterfaceType.GigabitEthernet => "Ethernet (1 Gbps)",
        NetworkInterfaceType.FastEthernetT or NetworkInterfaceType.FastEthernetFx => "Ethernet (100 Mbps)",
        NetworkInterfaceType.Ppp => "PPP / Dial-up",
        NetworkInterfaceType.Wwanpp or NetworkInterfaceType.Wwanpp2 => "Mobile broadband",
        NetworkInterfaceType.Tunnel => "VPN / Tunnel",
        NetworkInterfaceType.Loopback => "Loopback",
        _ => type.ToString(),
    };

    private static IEnumerable<UnicastIPAddressInformation> SafeUnicast(IPInterfaceProperties props)
    {
        try { return props.UnicastAddresses; }
        catch { return Array.Empty<UnicastIPAddressInformation>(); }
    }

    private static IEnumerable<GatewayIPAddressInformation> SafeGateways(IPInterfaceProperties props)
    {
        try { return props.GatewayAddresses; }
        catch { return Array.Empty<GatewayIPAddressInformation>(); }
    }

    private static string FormatMac(PhysicalAddress address)
    {
        var bytes = address.GetAddressBytes();
        if (bytes.Length == 0) return "\u2014";
        return string.Join(":", bytes.Select(b => b.ToString("X2")));
    }

    private static List<string> ReadDnsServers(string interfaceId, string transport, AddressFamily family)
    {
        var servers = new List<string>();
        try
        {
            var path = $@"SYSTEM\CurrentControlSet\Services\{transport}\Parameters\Interfaces\{interfaceId}";
            using var key = Registry.LocalMachine.OpenSubKey(path);
            if (key != null)
            {
                AddServers(key.GetValue("NameServer") as string, family, servers);
                AddServers(key.GetValue("DhcpNameServer") as string, family, servers);
            }

            if (servers.Count == 0)
            {
                using var global = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{transport}\Parameters");
                AddServers(global?.GetValue("NameServer") as string, family, servers);
            }
        }
        catch
        {
            // ignored
        }

        return servers;
    }

    private static void AddServers(string? raw, AddressFamily family, List<string> target)
    {
        if (string.IsNullOrWhiteSpace(raw)) return;

        foreach (var token in raw.Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!IPAddress.TryParse(token.Trim(), out var address)) continue;
            if (address.AddressFamily != family) continue;

            var text = address.ToString();
            if (!target.Contains(text))
                target.Add(text);
        }
    }
}
