using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Principal;
using System.Text;

namespace NetWatch;

internal static class NetworkActions
{
    public static bool IsElevated
    {
        get
        {
            try
            {
                using var identity = WindowsIdentity.GetCurrent();
                return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }
    }

    public static (bool Requested, Process? Process) RequestReset(IWin32Window? owner)
    {
        var answer = MessageBox.Show(
            owner,
            "Change IP / reset network?\n\n" +
            "NetWatch will release and renew the DHCP lease, flush the DNS cache and refresh the network configuration. " +
            "This requires administrator rights, briefly disconnects the connection and does not guarantee a new public IP.\n\n" +
            "Continue?",
            "Change IP / reset network",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2);

        if (answer != DialogResult.Yes)
            return (false, null);

        if (IsElevated)
        {
            Cursor.Current = Cursors.WaitCursor;
            try
            {
                var summary = RunResetCommands();
                MessageBox.Show(owner, summary, "Network reset", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            finally
            {
                Cursor.Current = Cursors.Default;
            }

            return (true, null);
        }

        try
        {
            var process = Process.Start(BuildElevatedStartInfo());
            return (true, process);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            // The user dismissed the UAC prompt.
            return (false, null);
        }
        catch (Exception ex)
        {
            MessageBox.Show(owner, "Could not start the elevated reset:\n" + ex.Message,
                "Network reset", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return (false, null);
        }
    }

    public static void RunElevatedReset()
    {
        Cursor.Current = Cursors.WaitCursor;
        try
        {
            var summary = RunResetCommands();
            MessageBox.Show(summary, "NetWatch \u2014 Network reset",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        finally
        {
            Cursor.Current = Cursors.Default;
        }
    }

    private static ProcessStartInfo BuildElevatedStartInfo()
    {
        var exe = Environment.ProcessPath ?? StartupRegistration.ExecutablePath;
        var info = new ProcessStartInfo
        {
            UseShellExecute = true,
            Verb = "runas",
            WorkingDirectory = AppPaths.BaseDirectory,
        };

        if (string.Equals(Path.GetFileName(exe), "dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            var dll = Path.Combine(AppContext.BaseDirectory, "NetWatch.dll");
            info.FileName = exe;
            info.Arguments = $"\"{dll}\" --reset-network";
        }
        else
        {
            info.FileName = exe;
            info.Arguments = "--reset-network";
        }

        return info;
    }

    private static string RunResetCommands()
    {
        var summary = new StringBuilder();

        var steps = new (string Arguments, string Label)[]
        {
            ("/release", "Released DHCP lease"),
            ("/flushdns", "Flushed DNS cache"),
            ("/renew", "Renewed DHCP lease"),
        };

        foreach (var step in steps)
        {
            var result = RunProcess("ipconfig.exe", step.Arguments, 30000);
            summary.AppendLine($"{step.Label}: {(result.Success ? "OK" : "failed")}");

            if (!result.Success && !string.IsNullOrWhiteSpace(result.Output))
                summary.AppendLine("  " + Compact(result.Output));
        }

        var (ipv4, gateway) = ReadCurrentAddress();
        summary.AppendLine();
        summary.AppendLine(ipv4 is null ? "Local IPv4: not available" : $"Local IPv4: {ipv4}");
        if (gateway is not null)
            summary.AppendLine($"Gateway: {gateway}");
        summary.AppendLine();
        summary.AppendLine("Public IP may take a few seconds to update. NetWatch will run a fresh check now.");

        return summary.ToString();
    }

    private static (bool Success, string Output) RunProcess(string fileName, string arguments, int timeoutMs)
    {
        try
        {
            var info = new ProcessStartInfo(fileName, arguments)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };

            using var process = Process.Start(info);
            if (process is null) return (false, "Process could not start");

            string output = process.StandardOutput.ReadToEnd();
            string error = process.StandardError.ReadToEnd();

            if (!process.WaitForExit(timeoutMs))
            {
                try { process.Kill(entireProcessTree: true); } catch { }
                return (false, "Timed out");
            }

            string combined = string.Join(" ", new[] { output.Trim(), error.Trim() }
                .Where(s => !string.IsNullOrWhiteSpace(s)));

            return (process.ExitCode == 0, combined);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static (string? Ipv4, string? Gateway) ReadCurrentAddress()
    {
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces()
                         .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                                     n.NetworkInterfaceType is not NetworkInterfaceType.Loopback and not NetworkInterfaceType.Tunnel))
            {
                IPInterfaceProperties props;
                try { props = nic.GetIPProperties(); }
                catch { continue; }

                string? gateway;
                try
                {
                    gateway = props.GatewayAddresses
                        .Select(g => g.Address)
                        .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any))
                        ?.ToString();
                }
                catch
                {
                    gateway = null;
                }

                string? ipv4 = null;
                try
                {
                    ipv4 = props.UnicastAddresses
                        .Select(a => a.Address)
                        .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork &&
                                             !IPAddress.IsLoopback(a) &&
                                             !a.ToString().StartsWith("169.254.", StringComparison.Ordinal))
                        ?.ToString();
                }
                catch
                {
                    // ignored
                }

                if (ipv4 is not null)
                    return (ipv4, gateway);
            }
        }
        catch
        {
            // ignored
        }

        return (null, null);
    }

    private static string Compact(string text)
    {
        text = string.Join(" ", text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Trim())
            .Where(s => s.Length > 0));

        return text.Length <= 240 ? text : text[..237] + "\u2026";
    }
}
