using System.Net.NetworkInformation;
using System.Net.Sockets;
using Windows.Networking.Connectivity;

namespace NotchApp.Services;

/// <summary>
/// The wired connection the PC is using, if any: read once when Control Center needs it (opening the
/// card, a tap), never polled. Ethernet counts when Windows routes the internet through a cable, or,
/// with no internet anywhere, when a physical wired adapter is connected to a network.
/// Virtual adapters (Hyper-V, VPNs, WSL, VirtualBox...) are left out.
/// </summary>
public sealed record EthernetLink(string Name, bool Internet, string Adapter, long SpeedBps, string? Ipv4)
{
    public static EthernetLink? Read()
    {
        try
        {
            var inet = NetworkInformation.GetInternetConnectionProfile();
            if (inet != null && inet.IsWlanConnectionProfile
                && inet.GetNetworkConnectivityLevel() == NetworkConnectivityLevel.InternetAccess)
                return null; // the internet goes over Wi-Fi: the tile stays Wi-Fi

            var profiles = inet != null && !inet.IsWlanConnectionProfile
                ? new[] { inet }.Concat(NetworkInformation.GetConnectionProfiles())
                : NetworkInformation.GetConnectionProfiles();
            foreach (var p in profiles)
            {
                if (p.IsWlanConnectionProfile || p.IsWwanConnectionProfile) continue;
                var level = p.GetNetworkConnectivityLevel();
                if (level == NetworkConnectivityLevel.None) continue;
                var id = p.NetworkAdapter?.NetworkAdapterId;
                if (id == null) continue;
                var nic = NetworkInterface.GetAllNetworkInterfaces()
                    .FirstOrDefault(n => Guid.TryParse(n.Id, out var g) && g == id.Value);
                if (nic == null || nic.OperationalStatus != OperationalStatus.Up || !IsWired(nic)) continue;
                var ip = nic.GetIPProperties().UnicastAddresses
                    .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString();
                return new EthernetLink(p.ProfileName, level == NetworkConnectivityLevel.InternetAccess,
                                        nic.Description, nic.Speed, ip);
            }
        }
        catch { }
        return null;
    }

    static bool IsWired(NetworkInterface n)
    {
        if (n.NetworkInterfaceType is not (NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet
            or NetworkInterfaceType.FastEthernetT or NetworkInterfaceType.FastEthernetFx or NetworkInterfaceType.Ethernet3Megabit))
            return false;
        var d = n.Description + " " + n.Name;
        string[] virtualWords = { "Virtual", "Hyper-V", "vEthernet", "VPN", "TAP-", "WireGuard", "VMware", "VirtualBox", "Loopback", "Tailscale", "ZeroTier" };
        return !virtualWords.Any(w => d.Contains(w, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>100 Mbps, 1 Gbps, 2.5 Gbps...</summary>
    public static string Speed(long bps) =>
        bps <= 0 ? "—" : bps >= 1_000_000_000 ? $"{bps / 1e9:0.#} Gbps" : $"{bps / 1_000_000} Mbps";
}
