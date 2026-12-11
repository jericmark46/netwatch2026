# NetWatch

A portable network connectivity monitor for Windows. NetWatch runs in the system tray, checks your
internet connection in the background and keeps a local log of status, latency, public IP, ISP,
DNS, Wi-Fi details, connection type and VPN state.

No installer, no browser and no cloud account. Everything is stored next to the executable.

## Features

- **Background monitoring** — lives in the notification area; closing the window hides it to the tray.
- **Connectivity probes** — ICMP ping, TCP 443, DNS lookup and an HTTP 204 captive-portal check.
- **Public IP** — public IPv4 and IPv6 (when the network has a global IPv6 route).
- **ISP and location** — ISP name, ASN, city, region, country and timezone.
- **Connection type** — Wi-Fi, Ethernet, USB tethering, Bluetooth tethering, mobile broadband, PPP.
- **Wi-Fi details** — SSID, signal strength, band, channel, radio type and authentication.
- **Mobile network** — 4G/5G generation and provider when a WWAN adapter is present.
- **VPN detection** — shows whether a VPN/tunnel adapter is active, and logs connect/disconnect events.
- **Local network** — private IPv4/IPv6, gateway, DNS servers, MAC address, link speed, DHCP/static.
- **Latency history chart** — automatically scales to the peak recorded latency:
  - **green** up to 90 ms
  - **amber** from 91 to 120 ms
  - **red** above 120 ms
- **Event log** — newest events first; every check records its status, ping, TCP and DNS results, and
  status, IP, ISP, DNS, network and VPN changes are recorded.
- **Daily logs** — CSV check history and a plain-text event log, kept for 14 days by default.
- **Desktop notifications** — online / limited / offline transitions appear in a single panel that is
  updated in place, so repeated changes never stack up. Click it to open the dashboard.
- **Useful actions** — check now, pause/resume, change check interval, reset network / change IP,
  clear logs and open the logs folder.
- **Start with Windows** — optional, starts minimized to the tray.
- **Single instance** — launching NetWatch again brings the existing window to the front.

## Requirements

- Windows 10 or Windows 11, x64.
- The published `NetWatch.exe` is self-contained and bundles the .NET runtime.
- Administrator rights are only needed for **Change IP / reset network**.

## Quick start

1. Put `NetWatch.exe` in a writable folder of your choice.
2. Double-click it. The dashboard opens and the tray icon appears.
3. Close the window to keep monitoring in the background.
4. Right-click the tray icon to open the dashboard, check now, pause, reset the network,
   clear/open logs or exit.

`settings.json` and the `logs` folder are created beside the executable on first run.
If the folder is read-only, NetWatch falls back to `%LOCALAPPDATA%\NetWatch`.

### Keyboard shortcuts

| Shortcut | Action |
| --- | --- |
| `Ctrl+R` | Run a connectivity check now |
| `Esc` | Hide the window to the tray |

## How monitoring works

Each check runs the following steps:

1. Enumerate active adapters and pick the one carrying the default route.
2. Read local addresses, gateway, DNS servers, MAC address, link speed and DHCP state.
3. Read Wi-Fi details from `netsh wlan show interfaces` (SSID, signal, band, channel, radio).
4. Read mobile broadband details from `netsh mbn show interfaces` when available.
5. Detect active VPN/tunnel adapters by name, description and adapter type.
6. Send ICMP pings, open a TCP connection to port 443, resolve a hostname and request an HTTP 204 page.
7. Look up the public IP and ISP/location (cached for 15 minutes).

A check is **Online** when the HTTP probe returns 204 (or a known Microsoft connect-test page),
**Limited** when the network responds but the probe is redirected or blocked, and **Offline** when
nothing gets through.

## Dashboard

| Card | Contents |
| --- | --- |
| Status header | Current state, last detail and latency, uptime, checks, average latency |
| Public IPv4 / IPv6 | Public address and when it was last seen |
| ISP / ASN | ISP name, ASN and country |
| Location | City, region, country and timezone |
| Connection | Network type, SSID and Wi-Fi details, adapter, local IPs, VPN state |
| Checks & DNS | Ping, TCP, DNS and HTTP probe results, IPv4/IPv6 DNS servers |
| Local network | Gateway, MAC, link speed, DHCP/static, active adapter count |
| Connectivity history | Latency chart with 90/120 ms quality bands |
| Event log | Newest-first list of per-check results, changes and actions |

## Data and logs

```
NetWatch.exe
settings.json
logs/
  checks-YYYY-MM-DD.csv    one row per check
  events-YYYY-MM-DD.log    one line per event
```

Logs are UTF-8 with a BOM so Excel and PowerShell display them correctly. Old logs are deleted
after `RetentionDays` (default 14).

Each check writes one line to the event log with its status, ping/TCP/DNS results, latency and HTTP
code, for example:

```
2026-12-11 14:15:03 | Check · status=Online · Full internet access · ping=OK · TCP=OK · DNS=OK (897 ms) · latency=509 ms · HTTP=204
```

Status, IP, ISP, DNS, network and VPN changes are written as additional lines.

### CSV columns

`timestamp, status, detail, latency_ms, ping_ok, tcp_ok, dns_ok, dns_ms, http_status,
public_ipv4, public_ipv6, isp, asn, country, city, region, timezone, network_type,
connection_kind, adapter, ssid, wifi_signal, wifi_band, wifi_channel, wifi_radio,
mobile_active, mobile_generation, mobile_provider, mobile_signal, local_ipv4, local_ipv6,
gateway, dns_v4, dns_v6, mac, vpn_active, vpn_name, error`

### settings.json

| Setting | Default | Meaning |
| --- | --- | --- |
| `IntervalSeconds` | `30` | Seconds between checks (10–3600) |
| `PingTargets` | `1.1.1.1`, `8.8.8.8` | Hosts used for ICMP probes |
| `HttpProbeUrl` | Google `generate_204` | Captive-portal probe URL |
| `StartMinimized` | `true` | Start hidden in the tray |
| `StartWithWindows` | `false` | Register in the current user's Run key |
| `NotifyOnStatusChange` | `true` | Show a desktop notification on status changes |
| `GeoCacheMinutes` | `15` | How long ISP/location results are cached |
| `RetentionDays` | `14` | Days of logs to keep |
| `HistoryPoints` | `120` | Points kept in the chart |

Edit the file while NetWatch is closed, or use the tray menu for the common options.

## Tray menu

- **Open dashboard**
- **Check now**
- **Change IP / reset network**
- **Pause / resume monitoring**
- **Start with Windows**
- **Start minimized to tray**
- **Open logs folder**
- **Clear logs**
- **About NetWatch**
- **Exit**

## Change IP / reset network

This action runs `ipconfig /release`, `ipconfig /flushdns` and `ipconfig /renew`.
It requires administrator rights, briefly disconnects the connection and **does not guarantee**
a new public IP (many ISPs keep the same address). The app asks for confirmation first and then
runs an immediate check.

## Build from source

Prerequisites: [.NET 10 SDK](https://dotnet.microsoft.com/) on Windows.

```powershell
dotnet build .\src\NetWatch\NetWatch.csproj -c Debug
dotnet run --project .\src\NetWatch\NetWatch.csproj
```

## Publish a portable build

```powershell
.\build-portable.ps1
```

or directly:

```powershell
dotnet publish .\src\NetWatch\NetWatch.csproj -c Release -o .\dist
```

The result is a single self-contained `dist\NetWatch.exe` with the .NET runtime bundled.
Copy that file anywhere and run it.

## Upload this project to GitHub

The project is ready to publish; nothing is uploaded automatically.

**Option A — Git command line**

```powershell
git init
git add .
git commit -m "Initial commit: NetWatch portable network monitor"
git branch -M main
git remote add origin https://github.com/<your-user>/<your-repo>.git
git push -u origin main
```

**Option B — GitHub website**

1. Create a new empty repository on GitHub.
2. Upload the source files (do not upload `bin`, `obj`, `dist`, `logs`, `settings.json` or the root exe).
3. Commit.

You can attach `dist\NetWatch.exe` to a GitHub **Release** instead of committing the binary.
A ready-to-use GitHub Actions workflow builds the app on every push
(`.github/workflows/build.yml`).

## Privacy

- All logs stay on this computer.
- Public IP and ISP lookups are sent to `api.ipify.org`, `ipinfo.io` and (as fallback) `ipapi.co`.
- The HTTP probe requests `connectivitycheck.gstatic.com/generate_204`.
- No analytics, accounts or telemetry.

## Known limitations

- Public IPv6 is only shown when the connection actually has a global IPv6 route.
- Mobile generation (4G/5G) requires the Windows Mobile Broadband service and a WWAN adapter;
  on USB/Bluetooth tethering the generation is reported as unknown.
- VPN detection is heuristic (adapter name/description/type). Split-tunnel VPNs may not be detected.
- ICMP may be blocked by some networks; the TCP, DNS and HTTP probes still determine connectivity.
- Public IP/ISP lookups depend on third-party services and their rate limits.

## License

Add a license of your choice before publishing (for example, MIT) if you want others to reuse
the code. No license file is included by default.
