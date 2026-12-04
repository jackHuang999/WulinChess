using System.Net.NetworkInformation;
using System.Net.Sockets;
using WulinChess.Api.Services.Interfaces;

namespace WulinChess.Api.Services;

/// <summary>以 .NET 的網卡資訊取得區域網路 IPv4 位址（桌機版使用）。</summary>
public sealed class LanAddress : ILanAddressProvider
{
    // Hyper-V、WSL、VMware、VPN 等虛擬網卡通常不是手機所在的網路，排到後面
    private static readonly string[] VirtualHints =
        { "virtual", "hyper-v", "vethernet", "vmware", "virtualbox", "wsl", "docker", "vpn", "fortinet", "tap-", "tunnel" };

    /// <summary>
    /// 實體網卡優先、其次有預設閘道者；排除迴路與自動私人位址（169.254.x.x）。
    /// 部分平台限制讀取網卡資訊：讀不到的項目略過，整份讀不到就回傳空清單。
    /// </summary>
    public IReadOnlyList<string> GetIPv4()
    {
        return Try(NetworkInterface.GetAllNetworkInterfaces, Array.Empty<NetworkInterface>())
            .Where(n => Try(() => n.OperationalStatus == OperationalStatus.Up
                                  && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel), false))
            .Select(n => (Nic: n, Props: Try<IPInterfaceProperties?>(n.GetIPProperties, null)))
            .Where(x => x.Props != null)
            .OrderBy(x => Try(() => IsVirtual(x.Nic), false) ? 1 : 0)
            .ThenByDescending(x => Try(() => HasGateway(x.Props!), false))
            .SelectMany(x => Try(() => x.Props!.UnicastAddresses.Select(a => a.Address).ToArray(), []))
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork)
            .Select(a => a.ToString())
            .Where(ip => !ip.StartsWith("169.254."))
            .Distinct()
            .ToList();
    }

    private static bool HasGateway(IPInterfaceProperties props) =>
        props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork);

    private static bool IsVirtual(NetworkInterface nic)
    {
        var text = $"{nic.Name} {nic.Description}".ToLowerInvariant();
        return VirtualHints.Any(text.Contains);
    }

    private static T Try<T>(Func<T> read, T fallback)
    {
        try { return read(); }
        catch (Exception ex) when (ex is NetworkInformationException or PlatformNotSupportedException
                                       or UnauthorizedAccessException or IOException or SocketException)
        {
            return fallback;
        }
    }
}
