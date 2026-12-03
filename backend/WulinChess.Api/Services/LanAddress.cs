using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace WulinChess.Api.Services;

/// <summary>本機的區域網路 IPv4 位址，供產生「其他裝置可連入」的網址（例如大廳 QR Code）。</summary>
public static class LanAddress
{
    // Hyper-V、WSL、VMware、VPN 等虛擬網卡通常不是手機所在的網路，排到後面
    private static readonly string[] VirtualHints =
        { "virtual", "hyper-v", "vethernet", "vmware", "virtualbox", "wsl", "docker", "vpn", "fortinet", "tap-", "tunnel" };

    /// <summary>實體網卡優先、其次有預設閘道者；排除迴路與自動私人位址（169.254.x.x）。</summary>
    public static List<string> GetIPv4()
    {
        return NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up
                        && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
            .Select(n => (Nic: n, Props: n.GetIPProperties()))
            .OrderBy(x => IsVirtual(x.Nic) ? 1 : 0)
            .ThenByDescending(x => x.Props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork))
            .SelectMany(x => x.Props.UnicastAddresses)
            .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
            .Select(a => a.Address.ToString())
            .Where(ip => !ip.StartsWith("169.254."))
            .Distinct()
            .ToList();
    }

    private static bool IsVirtual(NetworkInterface nic)
    {
        var text = $"{nic.Name} {nic.Description}".ToLowerInvariant();
        return VirtualHints.Any(text.Contains);
    }
}
